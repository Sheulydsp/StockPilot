using StockPilot.Application.Sales;

namespace StockPilot.Application.Coupons;

public sealed record CreateCouponCommand(
    string Code,
    bool Percentage,
    decimal Value,
    decimal Minimum,
    DateTimeOffset? ExpiresUtc,
    int? UsageLimit);

public sealed record PreviewCouponQuery(
    string Code,
    IReadOnlyList<SaleLineCommand> Items);

public sealed record CouponPreviewDto(
    string Code,
    decimal Discount,
    decimal Total);

public sealed record CouponDto(
    string Code,
    bool Percentage,
    decimal Value,
    decimal Minimum,
    DateTime? ExpiresUtc,
    int? UsageLimit,
    int Uses,
    bool Active);