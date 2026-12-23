namespace StockPilot.Domain.Audit;

public sealed class SecurityEvent
{
    public long Id { get; private set; }
    public DateTime OccurredUtc { get; private set; } = DateTime.UtcNow;
    public required string Action { get; init; }
    public required string Actor { get; init; }
    public required string Account { get; init; }
    public required string Detail { get; init; }
}
