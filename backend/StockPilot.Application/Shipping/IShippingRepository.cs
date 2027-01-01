using StockPilot.Domain.Sales;

namespace StockPilot.Application.Shipping;

public interface IShippingRepository
{
    Task<ShippingRates?> GetShippingRatesAsync(
        CancellationToken token);

    Task<ShippingRates> SaveRatesAsync(
        UpdateShippingRatesCommand command,
        CancellationToken token);
}