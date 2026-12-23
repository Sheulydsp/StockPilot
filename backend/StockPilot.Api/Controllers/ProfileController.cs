using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Customers;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Customer)]
[Route("api/customer/profile")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProfileController(AuthDbContext db, UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signIn) : ControllerBase
{
    public record Contact([Required, MaxLength(120)] string FullName, [Phone, MaxLength(32)] string? Phone);
    public record Address([Required, MaxLength(40)] string Label, [Required, MaxLength(120)] string RecipientName,
        [Required, MaxLength(240)] string AddressLine, [Required, MaxLength(100)] string City,
        [Required, MaxLength(20)] string PostalCode, bool MakeDefault);
    public record PasswordChange([Required] string CurrentPassword, [Required, StringLength(100, MinimumLength = 8)] string NewPassword);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        return user == null ? Unauthorized() : await Profile(user, token);
    }

    private async Task<IActionResult> Profile(IdentityUser user, CancellationToken token)
    {
        var entry = db.Entry(user);
        var primary = entry.Property<Guid?>("DefaultAddressId").CurrentValue;
        var addresses = await db.DeliveryAddresses.AsNoTracking().Where(a => a.CustomerId == user.Id)
            .OrderByDescending(a => a.Id == primary).ThenBy(a => a.Label).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.Label, a.RecipientName, a.AddressLine, a.City, a.PostalCode, IsDefault = a.Id == primary })
            .ToArrayAsync(token);
        return Ok(new { user.Email, user.EmailConfirmed, Phone = user.PhoneNumber,
            FullName = entry.Property<string>("FullName").CurrentValue,
            RegisteredUtc = entry.Property<DateTime?>("RegisteredUtc").CurrentValue, Addresses = addresses });
    }

    [HttpPut]
    public async Task<IActionResult> Update(Contact input, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        db.Entry(user).Property<string>("FullName").CurrentValue = input.FullName.Trim();
        var number = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
        if (number != user.PhoneNumber)
        {
            user.PhoneNumber = number;
            user.PhoneNumberConfirmed = false;
        }
        return await Save(user, token);
    }

    [HttpPost("addresses")]
    public Task<IActionResult> Add(Address input, CancellationToken token) => Write(null, input, token);

    [HttpPut("addresses/{id:guid}")]
    public Task<IActionResult> Edit(Guid id, Address input, CancellationToken token) => Write(id, input, token);

    private async Task<IActionResult> Write(Guid? id, Address input, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (input.RecipientName.Trim().Length < 2 || input.AddressLine.Trim().Length < 4 ||
            input.City.Trim().Length < 2 || input.PostalCode.Trim().Length < 2)
            return Problem(statusCode: 400, detail: "Enter a complete delivery address.");
        var row = id.HasValue ? await db.DeliveryAddresses.SingleOrDefaultAsync(a => a.CustomerId == user.Id && a.Id == id, token)
            : new DeliveryAddress { CustomerId = user.Id };
        if (row == null) return NotFound();
        if (!id.HasValue) db.DeliveryAddresses.Add(row);
        row.Label = input.Label.Trim();
        row.RecipientName = input.RecipientName.Trim();
        row.AddressLine = input.AddressLine.Trim();
        row.City = input.City.Trim();
        row.PostalCode = input.PostalCode.Trim();
        var primary = db.Entry(user).Property<Guid?>("DefaultAddressId");
        if (input.MakeDefault || primary.CurrentValue == null) primary.CurrentValue = row.Id;
        return await Save(user, token);
    }

    [HttpPut("addresses/{id:guid}/default")]
    public async Task<IActionResult> SetDefault(Guid id, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (!await db.DeliveryAddresses.AnyAsync(a => a.CustomerId == user.Id && a.Id == id, token)) return NotFound();
        db.Entry(user).Property<Guid?>("DefaultAddressId").CurrentValue = id;
        return await Save(user, token);
    }

    [HttpDelete("addresses/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        var mine = db.DeliveryAddresses.Where(a => a.CustomerId == user.Id);
        var row = await mine.SingleOrDefaultAsync(a => a.Id == id, token);
        if (row == null) return NotFound();
        db.DeliveryAddresses.Remove(row);
        var primary = db.Entry(user).Property<Guid?>("DefaultAddressId");
        if (primary.CurrentValue == id)
            primary.CurrentValue = await mine.Where(a => a.Id != id).OrderBy(a => a.Label).ThenBy(a => a.Id)
                .Select(a => (Guid?)a.Id).FirstOrDefaultAsync(token);
        return await Save(user, token);
    }

    private async Task<IActionResult> Save(IdentityUser user, CancellationToken token)
    {
        // Serialize address and default changes through the owner's Identity concurrency token.
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Problem(statusCode: 409, detail: "Profile changed. Refresh and try again."); }
        return await Profile(user, token);
    }

    [HttpPost("password"), EnableRateLimiting("auth-login")]
    public async Task<IActionResult> ChangePassword(PasswordChange input)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (input.CurrentPassword == input.NewPassword)
            return Problem(statusCode: 400, detail: "Choose a different password.");
        var result = await users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded) return Problem(statusCode: 400, detail: string.Join(" ", result.Errors.Select(e => e.Description)));
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }
}
