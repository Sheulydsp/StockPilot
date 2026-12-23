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

        var admin = await userManager.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
            var createResult = await userManager.CreateAsync(admin, password);
            if (!createResult.Succeeded)
                throw new InvalidOperationException($"Could not create bootstrap admin: {string.Join(" ", createResult.Errors.Select(error => error.Description))}");
        }

        if (!await userManager.IsInRoleAsync(admin, StockPilotRoles.Admin))
        {
            var roleResult = await userManager.AddToRoleAsync(admin, StockPilotRoles.Admin);
            if (!roleResult.Succeeded)
                throw new InvalidOperationException($"Could not assign the admin role: {string.Join(" ", roleResult.Errors.Select(error => error.Description))}");
        }
    }
}
