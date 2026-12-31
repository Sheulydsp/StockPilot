using StockPilot.Domain.Sales;

namespace StockPilot.Application.Sales;

public interface IOrderSettingsRepository
{
    Task<Coupon?> GetCouponByCodeAsync(
        string code,
        CancellationToken cancellationToken);

    Task<ShippingRates?> GetShippingRatesAsync(
        CancellationToken cancellationToken);
}
