namespace StockPilot.Application.Products;

public sealed record ProductDto(
    int Id,
    string Sku,
    string Name,
    string? Description,
    decimal UnitPrice,
    int StockQuantity,
    int ReorderLevel,
    bool IsLowStock,
    bool IsActive,
    int? CategoryId = null,
    string? CategoryName = null,
    Guid? PhotoVersion = null);

public sealed record CatalogChange(int? CategoryId, byte[]? Photo, bool RemovePhoto);
public sealed record CatalogFilter(int? CategoryId, decimal? MinPrice, decimal? MaxPrice);

public sealed record CreateProductCommand(
    string Sku,
    string Name,
    string? Description,
    decimal UnitPrice,
    int InitialStock,
    int ReorderLevel, CatalogChange? Catalog = null);

public sealed record AdjustStockCommand(int QuantityChange);
public sealed record UpdateProductCommand(string Sku, string Name, string? Description, decimal UnitPrice, int ReorderLevel, CatalogChange? Catalog = null);
public sealed record InventorySummaryDto(int ProductCount, int TotalUnits, int LowStockCount);
