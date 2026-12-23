using StockPilot.Domain.Products;
using StockPilot.Application.Common;

namespace StockPilot.Application.Products;

public interface IProductRepository
{
    Task<PagedResult<Product>> GetPageAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null);
    Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken);
    Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<bool> SkuExistsAsync(string sku, int? exceptProductId, CancellationToken cancellationToken);
    Task ApplyCatalogAsync(Product product, CatalogChange change, CancellationToken token);
    Task AddAsync(Product product, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task SaveStockAdjustmentAsync(Product product, int stockBefore, string actorId, string actorEmail, CancellationToken cancellationToken);
    Task SaveProductChangeAsync(Product product, string action, string oldValue, string newValue,
        string actorId, string actorEmail, CancellationToken cancellationToken);
}
