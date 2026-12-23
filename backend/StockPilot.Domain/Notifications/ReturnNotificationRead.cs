namespace StockPilot.Domain.Notifications;

// The original return request is the durable notification. Each admin has independent read state.
public sealed class ReturnNotificationRead
{
    public required string AdminId { get; init; }
    public int RequestId { get; init; }
    public DateTime ReadUtc { get; init; } = DateTime.UtcNow;
}
