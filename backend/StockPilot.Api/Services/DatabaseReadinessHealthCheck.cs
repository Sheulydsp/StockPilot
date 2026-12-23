using Microsoft.Extensions.Diagnostics.HealthChecks;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Services;

public sealed class DatabaseReadinessHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var inventory = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>();

        if (!await inventory.Database.CanConnectAsync(cancellationToken))
            return HealthCheckResult.Unhealthy("Inventory database is unavailable.");
        if (!await auth.Database.CanConnectAsync(cancellationToken))
            return HealthCheckResult.Unhealthy("Authentication database is unavailable.");

        return HealthCheckResult.Healthy("Inventory and authentication databases are reachable.");
    }
}
