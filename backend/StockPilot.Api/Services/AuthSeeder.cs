using StockPilot.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using StockPilot.Api.Controllers;

namespace StockPilot.Api.Services;

public static class AuthSeeder
{
    public static async Task SeedAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = services.GetRequiredService<UserManager<IdentityUser>>();

        foreach (var role in new[] { StockPilotRoles.Admin, StockPilotRoles.Customer, StockPilotRoles.Manager, StockPilotRoles.Warehouse })
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var roleResult = await roleManager.CreateAsync(new IdentityRole(role));
                if (!roleResult.Succeeded)
                    throw new InvalidOperationException($"Could not create the {role} role: {string.Join(" ", roleResult.Errors.Select(error => error.Description))}");
            }
        }

        var email = configuration["BootstrapAdmin:Email"]?.Trim();
        var password = configuration["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation("No bootstrap admin configured. Set BootstrapAdmin:Email and BootstrapAdmin:Password to create one.");
            return;
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            if (!await userManager.IsInRoleAsync(existing, StockPilotRoles.Admin))
            {
                logger.LogWarning(
                    "Bootstrap skipped. The configured email belongs to a non-admin account. No roles were changed.");
            }

            return;
        }

        var db = services.GetRequiredService<AuthDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();

        var admin = new IdentityUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true
        };

        var created = await userManager.CreateAsync(admin, password);
        if (!created.Succeeded)
            throw new InvalidOperationException("Could not create the bootstrap administrator.");

        var assigned = await userManager.AddToRoleAsync(admin, StockPilotRoles.Admin);
        if (!assigned.Succeeded)
            throw new InvalidOperationException("Could not assign the administrator role.");

        await transaction.CommitAsync();
    }
}
