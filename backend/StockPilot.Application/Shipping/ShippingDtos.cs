namespace StockPilot.Application.Shipping;

public sealed record ShippingRatesDto(
    int Id,
    decimal Standard,
    decimal? Express,
    decimal? FreeFrom);

public sealed record UpdateShippingRatesCommand(
    decimal Standard,
    decimal? Express,
    decimal? FreeFrom);