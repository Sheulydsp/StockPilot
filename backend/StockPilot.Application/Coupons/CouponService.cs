using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;

namespace StockPilot.Application.Coupons;

public sealed class CouponService(
    ICouponRepository coupons,
    IOrderSettingsRepository settings,
    ISaleProductLookup products) : ICouponService
{
    public Task<IReadOnlyList<CouponDto>> ListAsync(
        CancellationToken cancellationToken) =>
        coupons.ListAsync(cancellationToken);

    public async Task<CouponDto?> TryCreateAsync(
        CreateCouponCommand command,
        CancellationToken cancellationToken)
    {
        // Validate coupon business rules
        if (command.Value is <= 0 or > 999999999 ||
            (command.Percentage && command.Value >= 100) ||
            command.Minimum is < 0 or > 999999999 ||
            decimal.Round(command.Value, 2) != command.Value ||
            decimal.Round(command.Minimum, 2) != command.Minimum ||
            command.ExpiresUtc <= DateTimeOffset.UtcNow)
        {
            throw new ArgumentException(
                "Check the amounts and expiration. Percentages must be below 100 and amounts allow two decimal places.");
        }

        if (command.UsageLimit is < 1)
        {
            throw new ArgumentException(
                "Usage limit must be positive.");
        }

        // Create domain entity
        var coupon = new Coupon
        {
            Code = command.Code.ToUpperInvariant(),
            Percentage = command.Percentage,
            Value = command.Value,
            Minimum = command.Minimum,
            ExpiresUtc = command.ExpiresUtc?.UtcDateTime,
            UsageLimit = command.UsageLimit
        };

        // Persist coupon
        if (!await coupons.TryCreateAsync(
            coupon,
            cancellationToken))
        {
            return null;
        }

        // Map domain entity to response DTO
        return new CouponDto(
            coupon.Code,
            coupon.Percentage,
            coupon.Value,
            coupon.Minimum,
            coupon.ExpiresUtc,
            coupon.UsageLimit,
            coupon.Uses,
            coupon.Active);
    }

    public Task<bool> TrySetActiveAsync(
        string code,
        bool active,
        CancellationToken cancellationToken) =>
        coupons.TrySetActiveAsync(
            code,
            active,
            cancellationToken);

    public async Task<CouponPreviewDto> PreviewAsync(
        PreviewCouponQuery query,
        CancellationToken cancellationToken)
    {
        // Normalize coupon code
        var code = query.Code.Trim().ToUpperInvariant();

        // Retrieve coupon
        var coupon = await settings.GetCouponByCodeAsync(
            code,
            cancellationToken)
            ?? throw new ArgumentException(
                "Unknown coupon code.");

        // Reuse shared sale preparation
        var prepared =
            await SalePreparationService.PrepareAsync(
                products,
                query.Items,
                cancellationToken);

        // Apply discount without consuming coupon usage
        var sale = prepared.Sale;

        sale.ApplyCoupon(coupon);

        return new CouponPreviewDto(
            coupon.Code,
            sale.Discount,
            sale.Total);
    }
}