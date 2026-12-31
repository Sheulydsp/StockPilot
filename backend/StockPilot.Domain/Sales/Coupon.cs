namespace StockPilot.Domain.Sales;

public sealed class Coupon
{
    public required string Code { get; init; }
    public bool Percentage { get; init; }
    public decimal Value { get; init; }
    public decimal Minimum { get; init; }
    public DateTime? ExpiresUtc { get; init; }
    public int? UsageLimit { get; init; }
    public int Uses { get; private set; }
    public bool Active { get; set; } = true;

    internal decimal Calculate(decimal subtotal)
    {
        if (!Active) throw new ArgumentException("This coupon is inactive.");
        if (ExpiresUtc <= DateTime.UtcNow) throw new ArgumentException("This coupon has expired.");
        if (Uses >= UsageLimit) throw new ArgumentException("This coupon has reached its usage limit.");
        if (subtotal < Minimum) throw new ArgumentException($"This coupon requires a subtotal of USD {Minimum:F2}.");
        var discount = Percentage ? decimal.Round(subtotal * Value / 100m, 2, MidpointRounding.AwayFromZero) : Value;
        if (discount <= 0 || discount >= subtotal) throw new ArgumentException("This coupon cannot be applied to this subtotal.");
        return discount;
    }

    public void ApplyAndValidate(
    Sale sale,
    decimal? expectedTotal)
    {
        sale.ApplyCoupon(this);

        if (sale.Total != expectedTotal)
        {
            throw new ArgumentException(
                "The order total changed. Apply the coupon again.");
        }
    }

    public void RecordUse(Sale sale)
    {
        if (sale.CouponCode != Code)
        {
            throw new InvalidOperationException(
                "This coupon was not applied to the sale.");
        }

        Uses++;
    }
}
