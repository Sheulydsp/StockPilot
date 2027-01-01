using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Sales;
using StockPilot.Application.Shipping;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed class OrderSettingsRepository(
    InventoryDbContext db)
    : IOrderSettingsRepository, IShippingRepository
{
    public async Task<Coupon?> GetCouponByCodeAsync(
        string code,
        CancellationToken cancellationToken)
    {
        return await db.Coupons.FindAsync(
            [code],
            cancellationToken);
    }

    public async Task<ShippingRates?> GetShippingRatesAsync(
        CancellationToken cancellationToken)
    {
        return await db.ShippingRates
            .AsNoTracking()
            .SingleOrDefaultAsync(
                rate => rate.Id == 1,
                cancellationToken);
    }

    public async Task<ShippingRates> SaveRatesAsync(
        UpdateShippingRatesCommand command,
        CancellationToken token)
    {
        var rates = await db.ShippingRates
            .SingleAsync(
                rate => rate.Id == 1,
                token);

        rates.Standard = command.Standard;
        rates.Express = command.Express;
        rates.FreeFrom = command.FreeFrom;

        await db.SaveChangesAsync(token);

        return rates;
    }
}