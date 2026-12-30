namespace StockPilot.Application.Finance.DTOs;

public sealed record OrderStatusDto(
    string Label,
    int Count);

public sealed record RecentActivityDto(
    long Id,
    string EntityLabel,
    string Action,
    DateTime OccurredUtc);

public sealed record BestSellingProductDto(
    string Name,
    string Sku,
    int Units);

public sealed record ProfitTrendDto(
    DateOnly From,
    DateOnly To,
    ProfitTotals Totals);

public sealed record ProfitOverviewDto(
    ProfitTotals Totals,
    ProfitTotals Previous,
    int Orders,
    int PreviousOrders,
    IReadOnlyList<ProfitTrendDto> Trend,
    IReadOnlyList<OrderStatusDto> Statuses,
    IReadOnlyList<RecentActivityDto> Activity,
    IReadOnlyList<BestSellingProductDto> Best,
    decimal? Inventory,
    int Missing,
    int OutOfStock,
    int Low,
    int Healthy,
    int Pending,
    int Shipping,
    int Incoming);