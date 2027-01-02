using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using StockPilot.Api.Controllers;
using StockPilot.Api.Services;
using StockPilot.Tests.Api;

namespace StockPilot.Tests.Security;

public sealed class AuthSeederTests
{
    private const string Email = "bootstrap-target@example.test";
    private const string Password = "BootstrapTest123!";

    // Helper method for running the administrator seeder
    private static async Task SeedAsync(
        StockPilotApiFactory factory,
        string? email,
        string? password)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["BootstrapAdmin:Email"] = email,
                    ["BootstrapAdmin:Password"] = password
                })
            .Build();

        await using var scope =
            factory.Services.CreateAsyncScope();

        await AuthSeeder.SeedAsync(
            scope.ServiceProvider,
            config,
            NullLogger.Instance);
    }

    // Existing non-administrator accounts must never
    // automatically receive administrator privileges
    [Theory]
    [InlineData(StockPilotRoles.Customer)]
    [InlineData(StockPilotRoles.Manager)]
    [InlineData(StockPilotRoles.Warehouse)]
    [InlineData(null)]
    public async Task ExistingNonAdmin_KeepsOriginalRoles(
        string? role)
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        var account = new IdentityUser(Email)
        {
            Email = Email,
            EmailConfirmed = true
        };

        await using (var setup =
            factory.Services.CreateAsyncScope())
        {
            var users = setup.ServiceProvider
                .GetRequiredService<UserManager<IdentityUser>>();

            Assert.True(
                (await users.CreateAsync(
                    account,
                    "OriginalTest123!")).Succeeded);

            if (role is not null)
            {
                Assert.True(
                    (await users.AddToRoleAsync(
                        account,
                        role)).Succeeded);
            }
        }

        // Act
        await SeedAsync(factory, Email, Password);

        // Assert
        await using var check =
            factory.Services.CreateAsyncScope();

        var manager = check.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        var saved = await manager.FindByEmailAsync(Email);

        Assert.NotNull(saved);

        Assert.Equal(account.Id, saved.Id);

        var roles = await manager.GetRolesAsync(saved);

        Assert.DoesNotContain(
            StockPilotRoles.Admin,
            roles);

        if (role is null)
        {
            Assert.Empty(roles);
        }
        else
        {
            Assert.Equal(
                role,
                Assert.Single(roles));
        }

        Assert.Equal(
            account.PasswordHash,
            saved.PasswordHash);
    }

    // A genuinely new administrator should still be created
    [Fact]
    public async Task NewEmail_CreatesConfirmedAdmin()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        // Act
        await SeedAsync(factory, Email, Password);

        // Assert
        await using var check =
            factory.Services.CreateAsyncScope();

        var users = check.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        var admin = await users.FindByEmailAsync(Email);

        Assert.NotNull(admin);

        Assert.True(admin.EmailConfirmed);

        Assert.True(
            await users.CheckPasswordAsync(
                admin,
                Password));

        Assert.Equal(
            StockPilotRoles.Admin,
            Assert.Single(
                await users.GetRolesAsync(admin)));
    }

    // Repeated seeding must preserve an existing administrator
    [Fact]
    public async Task ExistingAdmin_KeepsIdentityPasswordAndSecurityStamp()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        await SeedAsync(factory, Email, Password);

        await using var before =
            factory.Services.CreateAsyncScope();

        var users = before.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        var original = await users.FindByEmailAsync(Email);

        Assert.NotNull(original);

        // Act - run the seeder again with a different password
        await SeedAsync(
            factory,
            Email,
            "DifferentTest456!");

        // Assert
        await using var after =
            factory.Services.CreateAsyncScope();

        var manager = after.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        var saved = await manager.FindByEmailAsync(Email);

        Assert.NotNull(saved);

        Assert.Equal(
            original.Id,
            saved.Id);

        Assert.Equal(
            original.PasswordHash,
            saved.PasswordHash);

        Assert.Equal(
            original.SecurityStamp,
            saved.SecurityStamp);

        Assert.Equal(
            StockPilotRoles.Admin,
            Assert.Single(
                await manager.GetRolesAsync(saved)));
    }

    // Missing configuration must prevent account creation
    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task MissingPassword_DoesNotCreateAccount(
        string? password)
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        // Act
        await SeedAsync(factory, Email, password);

        // Assert
        await using var check =
            factory.Services.CreateAsyncScope();

        var users = check.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        Assert.Null(
            await users.FindByEmailAsync(Email));
    }
}