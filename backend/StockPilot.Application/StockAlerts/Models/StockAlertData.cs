namespace StockPilot.Application.StockAlerts.Models;

public sealed record StockAlertData(
    int Id,
    string Name,
    string Sku,
    int StockQuantity,
    int ReorderLevel,
    long Sold,
    long Incoming,
    int? SupplierId,
    string? Supplier,
    decimal? UnitCost);