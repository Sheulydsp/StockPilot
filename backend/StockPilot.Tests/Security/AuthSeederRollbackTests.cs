using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using StockPilot.Api.Controllers;
using StockPilot.Api.Services;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Tests.Api;

namespace StockPilot.Tests.Security;

public sealed class AuthSeederRollbackTests
{
    [Fact]
    public async Task RoleAssignmentFails_RollsBackNewAdministrator()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        const string email = "rollback-admin@example.test";

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["BootstrapAdmin:Email"] = email,
                    ["BootstrapAdmin:Password"] = "RollbackTest123!"
                })
            .Build();

        await using (var scope =
            factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;

            var users = services
                .GetRequiredService<UserManager<IdentityUser>>();

            var db = services
                .GetRequiredService<AuthDbContext>();

            // Confirm the account does not already exist
            Assert.Null(
                await users.FindByEmailAsync(email));

            // Retrieve the administrator role ID
            var adminRoleId = await db.Roles
                .Where(r => r.Name == StockPilotRoles.Admin)
                .Select(r => r.Id)
                .SingleAsync();

            // Register a test-only validator
            var validator = new RejectAdminAssignment(
                db,
                adminRoleId);

            users.UserValidators.Add(validator);

            // Act and assert
            // Administrator role assignment must fail
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => AuthSeeder.SeedAsync(
                    services,
                    config,
                    NullLogger.Instance));

            // Confirm account creation succeeded before
            // role assignment failed
            Assert.True(
                validator.SawInsertedUser,
                "The user must exist in the database before role assignment fails.");
        }

        // Create a fresh dependency injection scope
        await using var check =
            factory.Services.CreateAsyncScope();

        var manager = check.ServiceProvider
            .GetRequiredService<UserManager<IdentityUser>>();

        // Verify that the transaction rolled back
        Assert.Null(
            await manager.FindByEmailAsync(email));
    }

    // Test-only Identity validator
    private sealed class RejectAdminAssignment(
        AuthDbContext db,
        string adminRoleId)
        : IUserValidator<IdentityUser>
    {
        public bool SawInsertedUser { get; private set; }

        public async Task<IdentityResult> ValidateAsync(
            UserManager<IdentityUser> manager,
            IdentityUser user)
        {
            // Allow normal account creation.
            // Reject only the pending Admin role assignment.
            var assigningAdmin = db.ChangeTracker
                .Entries<IdentityUserRole<string>>()
                .Any(e =>
                    e.State == EntityState.Added &&
                    e.Entity.UserId == user.Id &&
                    e.Entity.RoleId == adminRoleId);

            if (!assigningAdmin)
            {
                return IdentityResult.Success;
            }

            // Verify that the user was already inserted
            // inside the current transaction
            SawInsertedUser = await db.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == user.Id);

            // Simulate administrator role assignment failure
            return IdentityResult.Failed(
                new IdentityError
                {
                    Code = "TestAdminRoleRejected",
                    Description =
                        "Simulated administrator role assignment failure."
                });
        }
    }
}