namespace StockPilot.Application.Shipping;

public interface IShippingService
{
    Task<ShippingRatesDto> GetAsync(
        CancellationToken token);

    Task<ShippingRatesDto> UpdateAsync(
        UpdateShippingRatesCommand command,
        CancellationToken token);
}