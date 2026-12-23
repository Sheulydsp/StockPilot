using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StockPilot.Api.Contracts;
using StockPilot.Domain.Notifications;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    UserManager<IdentityUser> users,
    SignInManager<IdentityUser> signInManager,
    AuthDbContext auth,
    InventoryDbContext inventory,
    IConfiguration configuration) : ControllerBase
{
    [AllowAnonymous]
    [EnableRateLimiting("auth-email")]
    [HttpPost("register")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var user = new IdentityUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            EmailConfirmed = false
        };

        auth.Entry(user).Property<DateTime?>("RegisteredUtc").CurrentValue = DateTime.UtcNow;
        var createResult = await users.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            var detail = string.Join(" ", createResult.Errors.Select(error => error.Description));
            return BadRequest(new ProblemDetails { Title = "Registration failed", Detail = detail, Status = StatusCodes.Status400BadRequest });
        }

        var roleResult = await users.AddToRoleAsync(user, StockPilotRoles.Customer);
        if (!roleResult.Succeeded)
        {
            await users.DeleteAsync(user);
            var detail = string.Join(" ", roleResult.Errors.Select(error => error.Description));
            return Problem(title: "Could not assign the customer role", detail: detail, statusCode: StatusCodes.Status500InternalServerError);
        }

        await QueueEmailConfirmationAsync(user);
        return Ok(new { detail = "Account created. Check your email for a confirmation link before signing in." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-token")]
    [HttpPost("confirm-email")]
    public async Task<IActionResult> ConfirmEmail(ConfirmEmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null) return BadRequest(new ProblemDetails { Title = "Confirmation failed", Detail = "The confirmation link is invalid or expired." });
        var result = await users.ConfirmEmailAsync(user, request.Token);
        if (!result.Succeeded) return BadRequest(new ProblemDetails { Title = "Confirmation failed", Detail = "The confirmation link is invalid or expired." });
        return Ok(new { detail = "Email confirmed. You can now sign in." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-email")]
    [HttpPost("resend-confirmation")]
    public async Task<IActionResult> ResendConfirmation(EmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is not null && !user.EmailConfirmed)
            await QueueEmailConfirmationAsync(user);

        return Ok(new { detail = "If an unconfirmed account exists for that email, a confirmation link will be sent." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-email")]
    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(EmailRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is not null && user.EmailConfirmed)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = BuildFrontendLink("reset", user.Email!, token);
            inventory.EmailOutbox.Add(new EmailOutboxMessage(user.Email!, "Reset your StockPilot password",
                $"Use this link to reset your password. The link is single-use and expires.\n\n{link}"));
            await inventory.SaveChangesAsync();
        }
        return Ok(new { detail = "If an account exists for that email, a password reset link will be sent." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-token")]
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null) return BadRequest(new ProblemDetails { Title = "Password reset failed", Detail = "The reset link is invalid or expired." });
        // An invited staff member proves mailbox ownership with the initial setup token.
        if (user.PasswordHash == null && (await users.IsInRoleAsync(user, StockPilotRoles.Manager) ||
            await users.IsInRoleAsync(user, StockPilotRoles.Warehouse)))
            user.EmailConfirmed = true;
        var result = await users.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            var detail = string.Join(" ", result.Errors.Select(error => error.Description));
            return BadRequest(new ProblemDetails { Title = "Password reset failed", Detail = detail });
        }
        return Ok(new { detail = "Password reset. You can now sign in with your new password." });
    }

    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    [HttpPost("login")]
    [ProducesResponseType<AuthSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthSessionDto>> Login(LoginRequest request)
    {
        var result = await signInManager.PasswordSignInAsync(
            request.Email.Trim(), request.Password, isPersistent: false, lockoutOnFailure: true);

        if (result.RequiresTwoFactor)
            return Accepted(new { requiresTwoFactor = true });

        if (!result.Succeeded)
        {
            var attempted = request.Email.Trim();
            auth.RecordAccess("Sign-in failed", "Unauthenticated", attempted[..Math.Min(attempted.Length, 254)],
                result.IsLockedOut ? "Account locked" : result.IsNotAllowed ? "Confirmation required" : "Credentials rejected");
            await auth.SaveChangesAsync();
        }
        if (result.IsNotAllowed)
            return Unauthorized(new ProblemDetails { Title = "Email confirmation required", Detail = "Confirm your email before signing in.", Status = StatusCodes.Status401Unauthorized });
        if (!result.Succeeded)
            return Unauthorized(new ProblemDetails { Title = "Sign-in failed", Detail = "Email or password is incorrect.", Status = StatusCodes.Status401Unauthorized });

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            await signInManager.SignOutAsync();
            return Unauthorized();
        }

        var session = await CreateSessionAsync(user);
        auth.RecordAccess("Signed in", user.Email!, user.Email!, string.Join(", ", session.Roles));
        await auth.SaveChangesAsync();
        return Ok(session);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<AuthSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AuthSessionDto>> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? Unauthorized() : Ok(await CreateSessionAsync(user));
    }

    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout()
    {
        var email = User.Identity?.Name ?? "Unknown";
        await signInManager.SignOutAsync();
        auth.RecordAccess("Signed out", email, email, "Session ended");
        await auth.SaveChangesAsync();
        return NoContent();
    }

    private async Task<AuthSessionDto> CreateSessionAsync(IdentityUser user) =>
        new(user.Email ?? user.UserName ?? string.Empty, (await users.GetRolesAsync(user)).ToArray());

    private async Task QueueEmailConfirmationAsync(IdentityUser user)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = BuildFrontendLink("confirm", user.Email!, token);
        inventory.EmailOutbox.Add(new EmailOutboxMessage(user.Email!, "Confirm your StockPilot account",
            $"Confirm your email to activate your account.\n\n{link}"));
        await inventory.SaveChangesAsync();
    }

    private string BuildFrontendLink(string mode, string email, string token)
    {
        var baseUrl = configuration["Frontend:BaseUrl"]?.TrimEnd('/') ?? "http://localhost:5173";
        return $"{baseUrl}/?mode={Uri.EscapeDataString(mode)}&email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
    }
}

public static class StockPilotRoles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";
    public const string Manager = "Manager";
    public const string Warehouse = "WarehouseStaff";
    public const string Management = Admin + "," + Manager;
    public const string Operations = Management + "," + Warehouse;
    public static bool IsOperations(this System.Security.Claims.ClaimsPrincipal user) =>
        user.IsInRole(Admin) || user.IsInRole(Manager) || user.IsInRole(Warehouse);
    public static bool IsManagement(this System.Security.Claims.ClaimsPrincipal user) =>
        user.IsInRole(Admin) || user.IsInRole(Manager);
}
