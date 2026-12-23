using Microsoft.EntityFrameworkCore;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Services;

public sealed class EmailOutboxWorker(IServiceScopeFactory scopeFactory, ILogger<EmailOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = await ProcessBatchAsync(stoppingToken);
            if (!processed) await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task<bool> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var batch = await database.EmailOutbox.Where(message => message.Status == "Pending" && message.NextAttemptUtc <= DateTime.UtcNow)
            .OrderBy(message => message.CreatedUtc).Take(10).ToListAsync(cancellationToken);
        if (batch.Count == 0) return false;

        foreach (var message in batch)
        {
            try
            {
                await sender.SendAsync(message.Recipient, message.Subject, message.Body, cancellationToken);
                message.MarkSent();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                message.MarkFailed(exception.Message);
                logger.LogWarning(exception, "Email delivery failed for outbox message {MessageId}; retry scheduled.", message.Id);
            }
        }

        await database.SaveChangesAsync(cancellationToken);
        return true;
    }
}
