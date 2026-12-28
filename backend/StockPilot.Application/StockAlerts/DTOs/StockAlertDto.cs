namespace StockPilot.Application.StockAlerts.DTOs;

public sealed record StockAlertDto(
    int Id,
    string Name,
    string Sku,
    int StockQuantity,
    int ReorderLevel,
    long Sold,
    long Incoming,
    int? SupplierId,
    string? Supplier,
    decimal? UnitCost,
    decimal? DaysLeft,
    long Suggested);