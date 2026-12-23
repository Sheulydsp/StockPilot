using StockPilot.Domain.Products;
using StockPilot.Application.Common;

namespace StockPilot.Application.Products;

public sealed class InventoryService(IProductRepository products) : IInventoryService
{
    public async Task<PagedResult<ProductDto>> GetProductsAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null)
    {
        var result = await products.GetPageAsync(page, pageSize, search, sortBy, descending, includeInactive, cancellationToken, filter);
        return new PagedResult<ProductDto>(result.Items.Select(ToDto).ToArray(), result.Page, result.PageSize, result.TotalCount);
    }

    public Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken) => products.GetSummaryAsync(cancellationToken);

    public async Task<ProductDto?> GetProductByIdAsync(int productId, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        return product is null ? null : ToDto(product);
    }

    public async Task<ProductDto> CreateProductAsync(CreateProductCommand command, CancellationToken cancellationToken)
    {
        if (await products.SkuExistsAsync(command.Sku, null, cancellationToken))
            throw new InvalidOperationException($"A product with SKU '{command.Sku}' already exists.");

        var product = new Product(command.Sku, command.Name, command.UnitPrice,
            command.InitialStock, command.ReorderLevel, command.Description);

        if (command.Catalog != null) await products.ApplyCatalogAsync(product, command.Catalog, cancellationToken);
        await products.AddAsync(product, cancellationToken);
        await products.SaveChangesAsync(cancellationToken);
        return ToDto(product);
    }

    public async Task<ProductDto?> UpdateProductAsync(int productId, UpdateProductCommand command, string actorId,
        string actorEmail, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null) return null;
        if (await products.SkuExistsAsync(command.Sku, productId, cancellationToken))
            throw new InvalidOperationException($"A product with SKU '{command.Sku}' already exists.");

        var oldValue = $"SKU={product.Sku}; Name={product.Name}; Description={product.Description}; Price={product.UnitPrice}; Reorder={product.ReorderLevel}; Category={product.Category?.Name}; Photo={product.PhotoVersion}";
        product.UpdateDetails(command.Sku, command.Name, command.Description, command.UnitPrice, command.ReorderLevel);
        if (command.Catalog != null) await products.ApplyCatalogAsync(product, command.Catalog, cancellationToken);
        var newValue = $"SKU={product.Sku}; Name={product.Name}; Description={product.Description}; Price={product.UnitPrice}; Reorder={product.ReorderLevel}; Category={product.Category?.Name}; Photo={product.PhotoVersion}";
        await products.SaveProductChangeAsync(product, "Product updated", oldValue, newValue, actorId, actorEmail, cancellationToken);
        return ToDto(product);
    }

    public async Task<ProductDto?> SetProductActiveAsync(int productId, bool isActive, string actorId,
        string actorEmail, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null) return null;
        if (product.IsActive == isActive) return ToDto(product);

        var oldStatus = product.IsActive ? "Active" : "Inactive";
        product.SetActive(isActive);
        var newStatus = product.IsActive ? "Active" : "Inactive";
        var action = isActive ? "Product activated" : "Product deactivated";
        await products.SaveProductChangeAsync(product, action, oldStatus,
            newStatus, actorId, actorEmail, cancellationToken);
        return ToDto(product);
    }

    public async Task<ProductDto?> AdjustStockAsync(int productId, AdjustStockCommand command, string actorId, string actorEmail, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null) return null;

        var stockBefore = product.StockQuantity;
        product.AdjustStock(command.QuantityChange);
        await products.SaveStockAdjustmentAsync(product, stockBefore, actorId, actorEmail, cancellationToken);
        return ToDto(product);
    }

    private static ProductDto ToDto(Product product) => new(
        product.Id, product.Sku, product.Name, product.Description, product.UnitPrice,
        product.StockQuantity, product.ReorderLevel, product.IsLowStock, product.IsActive, product.CategoryId, product.Category?.Name, product.PhotoVersion);
}
