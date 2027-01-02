using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using StockPilot.Api.Controllers;
using StockPilot.Api.Services;
using StockPilot.Tests.Api;

namespace StockPilot.Tests.Security;

public sealed class AuthSeederConfigurationTests
{
    private const string Email = "config-target@example.test";
    private const string Password = "ConfigTest123!";

    // Missing email configuration must prevent account creation
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MissingEmail_SkipsCreation(
        string? email)
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        var log = new TestLogger();

        var before = await UserIdsAsync(factory);

        // Act
        await SeedAsync(
            factory,
            email,
            Password,
            log);

        // Assert
        Assert.Equal(
            before,
            await UserIdsAsync(factory));

        Assert.Contains(
            log.Entries,
            e => e.Level == LogLevel.Information &&
                 e.Message.Contains(
                     "No bootstrap admin configured"));
    }

    // Invalid passwords must prevent administrator creation
    [Theory]
    [InlineData("Ab1!")]
    [InlineData("lowercase123!")]
    [InlineData("UPPERCASE123!")]
    [InlineData("NoDigitsHere!")]
    public async Task InvalidPassword_RejectsCreation(
        string password)
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        var log = new TestLogger();

        var before = await UserIdsAsync(factory);

        // Act
        var error = await Assert.ThrowsAsync<
            InvalidOperationException>(
                () => SeedAsync(
                    factory,
                    Email,
                    password,
                    log));

        // Assert
        Assert.Contains(
            "Could not create the bootstrap administrator",
            error.Message);

        // Password must not appear in exception details
        Assert.DoesNotContain(
            password,
            error.ToString());

        // No new account should exist
        Assert.Equal(
            before,
            await UserIdsAsync(factory));

        // Password must not appear in logs
        Assert.All(
            log.Entries,
            e => Assert.DoesNotContain(
                password,
                e.Message));
    }

    // Existing customer must produce a security warning
    // without exposing sensitive information
    [Fact]
    public async Task ExistingCustomer_LogsOneWarningWithoutCredentials()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        var log = new TestLogger();

        await using (var setup =
            factory.Services.CreateAsyncScope())
        {
            var users = setup.ServiceProvider
                .GetRequiredService<UserManager<IdentityUser>>();

            var customer = new IdentityUser(Email)
            {
                Email = Email,
                EmailConfirmed = true
            };

            Assert.True(
                (await users.CreateAsync(
                    customer,
                    "CustomerTest123!")).Succeeded);

            Assert.True(
                (await users.AddToRoleAsync(
                    customer,
                    StockPilotRoles.Customer)).Succeeded);
        }

        // Act
        await SeedAsync(
            factory,
            Email,
            Password,
            log);

        // Assert exactly one warning
        var warning = Assert.Single(
            log.Entries,
            e => e.Level == LogLevel.Warning);

        Assert.Contains(
            "non-admin account",
            warning.Message);

        // Verify sensitive information is absent
        Assert.All(log.Entries, e =>
        {
            Assert.DoesNotContain(
                Email,
                e.Message,
                StringComparison.OrdinalIgnoreCase);

            Assert.DoesNotContain(
                Password,
                e.Message);
        });

        // Verify the original customer role is unchanged
        await using var check =
            factory.Services.CreateAsyncScope();

        var manager = check.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        var saved = await manager.FindByEmailAsync(Email);

        Assert.NotNull(saved);

        Assert.Equal(
            StockPilotRoles.Customer,
            Assert.Single(
                await manager.GetRolesAsync(saved)));
    }

    // Existing administrators must not trigger conflict warnings
    [Fact]
    public async Task ExistingAdmin_DoesNotLogConflictWarning()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        // Create an administrator
        await SeedAsync(
            factory,
            Email,
            Password,
            new TestLogger());

        var log = new TestLogger();

        // Act - run initialization again
        await SeedAsync(
            factory,
            Email,
            Password,
            log);

        // Assert
        Assert.DoesNotContain(
            log.Entries,
            e => e.Level >= LogLevel.Warning);
    }

    // Retrieve all persisted user IDs
    private static async Task<string[]> UserIdsAsync(
        StockPilotApiFactory factory)
    {
        await using var scope =
            factory.Services.CreateAsyncScope();

        var users = scope.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        return await users.Users
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToArrayAsync();
    }

    // Execute the seeder using temporary configuration
    private static async Task SeedAsync(
        StockPilotApiFactory factory,
        string? email,
        string password,
        ILogger log)
    {
        var settings = new Dictionary<string, string?>
        {
            ["BootstrapAdmin:Password"] = password
        };

        if (email is not null)
        {
            settings["BootstrapAdmin:Email"] = email;
        }

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        await using var scope =
            factory.Services.CreateAsyncScope();

        await AuthSeeder.SeedAsync(
            scope.ServiceProvider,
            config,
            log);
    }

    // Test-only logger for capturing log messages
    private sealed class TestLogger : ILogger
    {
        public List<(LogLevel Level, string Message)> Entries
        { get; } = [];

        public IDisposable? BeginScope<TState>(
            TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);

            Entries.Add((
                logLevel,
                exception is null
                    ? message
                    : message + "\n" + exception));
        }
    }
}