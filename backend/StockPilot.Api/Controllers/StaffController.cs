using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Notifications;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Admin), Route("api/admin/staff")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StaffController(AuthDbContext auth, UserManager<IdentityUser> users,
    InventoryDbContext inventory, IConfiguration config) : ControllerBase
{
    private string Actor => User.Identity?.Name ?? "Administrator";
    public record Invite([Required, EmailAddress, MaxLength(254)] string Email, [Required] string Role);
    public record Access([Required] string Role, [Required] bool? Enabled);
    private static bool StaffRole(string role) => role is StockPilotRoles.Manager or StockPilotRoles.Warehouse;
    private static readonly DateTimeOffset Disabled = new(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token)
    {
        var rows = await (from user in auth.Users.AsNoTracking()
            join link in auth.UserRoles on user.Id equals link.UserId
            join role in auth.Roles on link.RoleId equals role.Id
            where role.Name == StockPilotRoles.Manager || role.Name == StockPilotRoles.Warehouse
            orderby user.Email
            select new { user.Id, user.Email, Role = role.Name, Pending = user.PasswordHash == null, user.LockoutEnd })
            .ToListAsync(token);
        return Ok(rows.Select(r => new {r.Id, r.Email, r.Role, r.Pending, Enabled = r.LockoutEnd != Disabled}));
    }

    [HttpPost]
    public async Task<IActionResult> Create(Invite input, CancellationToken token)
    {
        if (!StaffRole(input.Role)) return BadRequest();
        var email = input.Email.Trim();
        if (await users.FindByEmailAsync(email) != null)
            return Problem(statusCode:409, detail:"This email already has an account. Use a separate staff email.");
        var user = new IdentityUser { Email=email, UserName=email, LockoutEnabled=true };
        await using (var transaction = await auth.Database.BeginTransactionAsync(token))
        {
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) return Problem(statusCode:400, detail:string.Join(" ",created.Errors.Select(e=>e.Description)));
            auth.RecordAccess("Staff invited", Actor, email, input.Role);
            var assigned = await users.AddToRoleAsync(user,input.Role);
            if (!assigned.Succeeded) return Problem(statusCode:409, detail:"Could not assign the requested role.");
            await transaction.CommitAsync(token);
        }
        await InviteByEmail(user,token);
        return NoContent();
    }

    private async Task InviteByEmail(IdentityUser user, CancellationToken token)
    {
        var secret = await users.GeneratePasswordResetTokenAsync(user);
        var root = (config["Frontend:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');
        var link = $"{root}/?mode=reset&email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(secret)}";
        inventory.EmailOutbox.Add(new EmailOutboxMessage(user.Email!, "Set up your StockPilot staff account",
            $"Set your password using this single-use link, then sign in with your staff email.\n\n{link}"));
        await inventory.SaveChangesAsync(token);
    }

    private async Task<IdentityUser?> FindStaff(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user == null) return null;
        var roles = await users.GetRolesAsync(user);
        return roles.Count == 1 && StaffRole(roles[0]) ? user : null;
    }

    [HttpPost("{id}/invite")]
    public async Task<IActionResult> Resend(string id, CancellationToken token)
    {
        var user = await FindStaff(id);
        if (user == null || user.PasswordHash != null || user.LockoutEnd == Disabled) return NotFound();
        auth.RecordAccess("Invitation renewed", Actor, user.Email!, "Previous setup link invalidated");
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) return Conflict();
        await InviteByEmail(user,token);
        return NoContent();
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, Access input, CancellationToken token)
    {
        if (!StaffRole(input.Role)) return BadRequest();
        var user = await FindStaff(id);
        if (user == null) return NotFound();
        var link = await auth.UserRoles.SingleAsync(r=>r.UserId==id,token);
        var roleId = await auth.Roles.Where(r=>r.Name==input.Role).Select(r=>r.Id).SingleAsync(token);
        if (link.RoleId != roleId)
        {
            var previous = await auth.Roles.Where(r=>r.Id==link.RoleId).Select(r=>r.Name).SingleAsync(token);
            auth.RecordAccess("Role changed", Actor, user.Email!, $"{previous} → {input.Role}");
            auth.UserRoles.Remove(link);
            auth.UserRoles.Add(new IdentityUserRole<string> {UserId=id,RoleId=roleId});
        }
        if ((user.LockoutEnd == Disabled) == input.Enabled)
            auth.RecordAccess(input.Enabled == true ? "Staff enabled" : "Staff disabled", Actor, user.Email!, input.Role);
        user.LockoutEnabled = true;
        user.LockoutEnd = input.Enabled == false ? Disabled : null;
        // Identity persists the role, account state and stamp in the same SaveChanges.
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded)
            return Problem(statusCode:409,detail:"Staff access changed. Refresh and try again.");
        if (input.Enabled == true && user.PasswordHash == null) await InviteByEmail(user,token);
        return NoContent();
    }
}
