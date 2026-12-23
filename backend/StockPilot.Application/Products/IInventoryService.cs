namespace StockPilot.Application.Products;
using StockPilot.Application.Common;

public interface IInventoryService
{
    Task<PagedResult<ProductDto>> GetProductsAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null);
    Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken);
    Task<ProductDto?> GetProductByIdAsync(int productId, CancellationToken cancellationToken);
    Task<ProductDto> CreateProductAsync(CreateProductCommand command, CancellationToken cancellationToken);
    Task<ProductDto?> UpdateProductAsync(int productId, UpdateProductCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<ProductDto?> SetProductActiveAsync(int productId, bool isActive, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task<ProductDto?> AdjustStockAsync(int productId, AdjustStockCommand command, string actorId, string actorEmail, CancellationToken cancellationToken);
}
