using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using StockPilot.Api.Contracts;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize, Route("api/auth/two-factor")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TwoFactorController(UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn,
    AuthDbContext db) : ControllerBase
{
    public record Verification([Required, MaxLength(32)] string Code, bool Recovery);
    public record Settings([Required, MaxLength(100)] string Password, [MaxLength(32)] string? Code, bool Recovery);
    private static string Normalize(string code) => code.Trim().Replace(" ", "").Replace("-", "");

    [HttpGet]
    public async Task<IActionResult> Status()
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        return Ok(new { enabled = user.TwoFactorEnabled,
            remaining = user.TwoFactorEnabled ? await users.CountRecoveryCodesAsync(user) : 0 });
    }

    [AllowAnonymous, HttpPost("verify"), EnableRateLimiting("auth-factor")]
    public async Task<IActionResult> Verify(Verification request)
    {
        var user = await signIn.GetTwoFactorAuthenticationUserAsync();
        if (user == null || !user.TwoFactorEnabled || !await signIn.CanSignInAsync(user) || await users.IsLockedOutAsync(user))
            return Problem(statusCode:401, detail:"Sign-in expired or unavailable. Start again with your password.");

        var result = request.Recovery
            ? await signIn.TwoFactorRecoveryCodeSignInAsync(request.Code.Trim())
            : await signIn.TwoFactorAuthenticatorSignInAsync(Normalize(request.Code), false, false);
        var method = request.Recovery ? "Recovery code" : "Authenticator";
        db.RecordAccess(result.Succeeded ? "Signed in" : "Verification failed", user.Email!, user.Email!, method);
        await db.SaveChangesAsync();
        if (!result.Succeeded)
            return Problem(statusCode:401,detail:result.IsLockedOut ? "Account temporarily locked." : "Invalid or expired code. Try again.");
        return Ok(new AuthSessionDto(user.Email!, (await users.GetRolesAsync(user)).ToArray()));
    }

    [AllowAnonymous, HttpPost("cancel")]
    public async Task<IActionResult> Cancel()
    {
        await HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        return NoContent();
    }

    [HttpPost("{operation:regex(^(setup|enable|disable|regenerate)$)}"), EnableRateLimiting("auth-factor")]
    public async Task<IActionResult> Change(string operation, Settings input)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        var settingUp = operation is "setup" or "enable";
        if (user.TwoFactorEnabled == settingUp)
            return Problem(statusCode:409, detail:"Your security settings changed. Reopen Two-factor authentication.");
        if (await users.IsLockedOutAsync(user) || !await users.CheckPasswordAsync(user, input.Password))
            return Problem(statusCode:400,detail:"Check your current password or try again later.");

        if (operation == "setup")
        {
            if (!(await users.ResetAuthenticatorKeyAsync(user)).Succeeded) return Conflict();
            await signIn.RefreshSignInAsync(user);
            return Ok(new { key = await users.GetAuthenticatorKeyAsync(user) });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var code = input.Code ?? "";
        var verified = input.Recovery
            ? operation == "disable" && (await users.RedeemTwoFactorRecoveryCodeAsync(user, code.Trim())).Succeeded
            : await users.GetAuthenticatorKeyAsync(user) != null &&
                await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, Normalize(code));
        if (!verified) return Problem(statusCode:400,detail:"Invalid code. Check the current code and try again.");

        if (operation != "regenerate" && !(await users.SetTwoFactorEnabledAsync(user, operation == "enable")).Succeeded)
            return Conflict();
        var disabling = operation == "disable";
        if (disabling && !(await users.ResetAuthenticatorKeyAsync(user)).Succeeded) return Conflict();
        var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(user, disabling ? 0 : 10))?.ToArray();
        if (codes == null || !disabling && codes.Length != 10) return Conflict();
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) return Conflict();
        var action = operation switch {
            "enable" => "Two-factor enabled", "disable" => "Two-factor disabled", _ => "Recovery codes replaced"
        };
        db.RecordAccess(action, user.Email!, user.Email!, input.Recovery ? "Recovery code" : "Authenticator");
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        await signIn.RefreshSignInAsync(user);
        return Ok(new { codes });
    }
}
