namespace StockPilot.Application.Coupons;

public interface ICouponService
{
    Task<IReadOnlyList<CouponDto>> ListAsync(
        CancellationToken cancellationToken);

    // Returns null only when the coupon code already exists.
    Task<CouponDto?> TryCreateAsync(
        CreateCouponCommand command,
        CancellationToken cancellationToken);

    // Returns false only when the coupon code does not exist.
    Task<bool> TrySetActiveAsync(
        string code,
        bool active,
        CancellationToken cancellationToken);

    // Calculates the discount without consuming a use or changing stock.
    Task<CouponPreviewDto> PreviewAsync(
        PreviewCouponQuery query,
        CancellationToken cancellationToken);
}
