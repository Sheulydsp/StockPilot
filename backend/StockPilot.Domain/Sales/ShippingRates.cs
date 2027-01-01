namespace StockPilot.Domain.Sales;

public sealed class ShippingRates
{
    public int Id { get; init; } = 1;

    public decimal Standard { get; set; }

    public decimal? Express { get; set; } = 12m;

    public decimal? FreeFrom { get; set; }

    public static void ValidateAmounts(
        decimal standard,
        decimal? express,
        decimal? freeFrom)
    {
        static bool Valid(decimal? amount) =>
            amount is null ||
            (amount is >= 0 and <= 999999 &&
             decimal.Round(amount.Value, 2) == amount);

        if (!Valid(standard) ||
            !Valid(express) ||
            !Valid(freeFrom))
        {
            throw new ArgumentException(
                "Enter amounts between $0 and $999,999 with up to two decimal places.");
        }
    }

    public decimal Fee(
        string method,
        decimal merchandise) => method switch
        {
            "Standard" => merchandise >= FreeFrom
                ? 0m
                : Standard,

            "Express" when Express.HasValue
                => Express.Value,

            _ => throw new ArgumentException(
                "This delivery option is unavailable. Refresh your cart.")
        };
}