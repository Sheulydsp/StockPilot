using StockPilot.Domain.Sales;

namespace StockPilot.Application.Coupons;

public interface ICouponRepository
{
    Task<IReadOnlyList<CouponDto>> ListAsync(
        CancellationToken cancellationToken);

    // Returns false only when the coupon code already exists.
    Task<bool> TryCreateAsync(
        Coupon coupon,
        CancellationToken cancellationToken);

    // Returns false only when the code does not exist.
    Task<bool> TrySetActiveAsync(
        string code,
        bool active,
        CancellationToken cancellationToken);
}