using StockPilot.Application.Finance.DTOs;

namespace StockPilot.Application.Finance.Models;

public sealed record InventorySnapshot(
    int StockQuantity,
    int ReorderLevel,
    decimal? UnitCost);

public sealed record ProfitQueryData(
    InventorySnapshot[] Products,
    OrderStatusDto[] Statuses,
    RecentActivityDto[] Activity,
    int Pending,
    int Shipping,
    int Incoming);