namespace StockPilot.Domain.Sales;

public sealed class ShippingRates
{
    public int Id { get; init; } = 1;
    public decimal Standard { get; set; }
    public decimal? Express { get; set; } = 12m;
    public decimal? FreeFrom { get; set; }

    public decimal Fee(string method, decimal merchandise) => method switch
    {
        "Standard" => merchandise >= FreeFrom ? 0m : Standard,
        "Express" when Express.HasValue => Express.Value,
        _ => throw new ArgumentException("This delivery option is unavailable. Refresh your cart.")
    };
}
