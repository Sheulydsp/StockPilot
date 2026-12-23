using Microsoft.EntityFrameworkCore;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Services;

public sealed class PaymentWorker(IServiceScopeFactory scopes, ITestGateway gateway, ILogger<PaymentWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (!gateway.Enabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(token))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
                var now = DateTime.UtcNow;
                var refunds = await db.TestRefunds.Where(r => (r.State == "Queued" || r.State == "Pending") && r.NextAttemptUtc <= now)
                    .OrderBy(r => r.NextAttemptUtc).Select(r => r.Id).Take(50).ToListAsync(token);
                foreach (var id in refunds) await Run(s => s.Dispatch(id, token));
                var ids = await db.CustomerOrders.Where(o => o.PaymentStatus == "Pending" &&
                    (o.SessionId != null || o.CreatedUtc <= now.AddMinutes(-14))).Select(o => o.Id).ToListAsync(token);
                foreach (var id in ids) await Run(async s => {
                    var order = await s.Orders.SingleAsync(o => o.Id == id, token);
                    await s.Sync(order, "refresh", token);
                });
            }
            catch (Exception) when (!token.IsCancellationRequested) { log.LogWarning("Payment reconciliation delayed."); }
        }
    }

    private async Task Run(Func<PaymentService,Task> work)
    {
        await using var scope = scopes.CreateAsyncScope();
        try { await work(scope.ServiceProvider.GetRequiredService<PaymentService>()); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning("Stripe test operation delayed ({Type}).", ex.GetType().Name);
        }
    }
}
