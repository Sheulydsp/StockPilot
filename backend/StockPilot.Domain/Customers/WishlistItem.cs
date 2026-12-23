using StockPilot.Domain.Products;

namespace StockPilot.Domain.Customers;

public sealed class WishlistItem
{
    public required string CustomerId { get; init; }
    public int ProductId { get; init; }
    public Product Product { get; private set; } = null!;
    public DateTime SavedUtc { get; init; } = DateTime.UtcNow;
}
