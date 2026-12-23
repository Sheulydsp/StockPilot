namespace StockPilot.Domain.Sales;

// Stored with the return or cancellation, then dispatched after the stock transaction commits.
public sealed class TestRefund
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int OrderId { get; set; }
    public CustomerOrder Order { get; set; } = null!;
    public decimal Amount { get; set; }
    public string State { get; set; } = "Queued";
    public string? ProviderId { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime NextAttemptUtc { get; set; } = DateTime.UtcNow;
}
