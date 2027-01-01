using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Products;
using StockPilot.Domain.Products;
using StockPilot.Domain.Audit;
using StockPilot.Application.Common;

namespace StockPilot.Infrastructure.Persistence;

public sealed class ProductRepository(
    InventoryDbContext database)
    : IProductRepository, ISaleProductLookup
{
    public async Task<PagedResult<Product>> GetPageAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null)
    {
        var query = database.Products.Include(p => p.Category).AsNoTracking();
        if (filter?.CategoryId is int id) query = id == 0 ? query.Where(p => p.CategoryId == null) : query.Where(p => p.CategoryId == id);
        if (filter?.MinPrice is decimal min) query = query.Where(p => p.UnitPrice >= min);
        if (filter?.MaxPrice is decimal max) query = query.Where(p => p.UnitPrice <= max);
        if (!includeInactive) query = query.Where(product => product.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(product => product.Name.ToUpper().Contains(term.ToUpper()) || product.Sku.Contains(term.ToUpper()));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        IOrderedQueryable<Product> ordered = (sortBy.ToLowerInvariant(), descending) switch
        {
            ("sku", false) => query.OrderBy(product => product.Sku),
            ("sku", true) => query.OrderByDescending(product => product.Sku),
            ("price", false) => query.OrderBy(product => (double)product.UnitPrice),
            ("price", true) => query.OrderByDescending(product => (double)product.UnitPrice),
            ("stock", false) => query.OrderBy(product => product.StockQuantity),
            ("stock", true) => query.OrderByDescending(product => product.StockQuantity),
            (_, true) => query.OrderByDescending(product => product.Name),
            _ => query.OrderBy(product => product.Name)
        };
        var items = await ordered.ThenBy(product => product.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedResult<Product>(items, page, pageSize, totalCount);
    }

    public async Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken)
    {
        var summary = await database.Products.AsNoTracking().Where(product => product.IsActive).GroupBy(_ => 1)
            .Select(group => new InventorySummaryDto(group.Count(), group.Sum(product => product.StockQuantity),
                group.Count(product => product.StockQuantity <= product.ReorderLevel)))
            .SingleOrDefaultAsync(cancellationToken);
        return summary ?? new InventorySummaryDto(0, 0, 0);
    }

    public async Task<IReadOnlyDictionary<int, Product>>
    GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken)
    {
        return await database.Products
            .AsTracking()
            .Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(
                p => p.Id,
                cancellationToken);
    }

    public Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        database.Products.Include(p => p.Category).SingleOrDefaultAsync(product => product.Id == id, cancellationToken);

    public Task<bool> SkuExistsAsync(string sku, int? exceptProductId, CancellationToken cancellationToken)
    {
        var normalizedSku = sku.Trim().ToUpperInvariant();
        return database.Products.AnyAsync(product => product.Sku == normalizedSku
            && (!exceptProductId.HasValue || product.Id != exceptProductId.Value), cancellationToken);
    }

    public async Task ApplyCatalogAsync(Product product, CatalogChange change, CancellationToken token)
    {
        var category = change.CategoryId is int id
            ? await database.Categories.FindAsync([id], token) ?? throw new ArgumentException("Select an existing category.")
            : null;
        var version = product.PhotoVersion;
        if (change.Photo != null || change.RemovePhoto)
        {
            var photo = version.HasValue ? await database.ProductPhotos.FindAsync([product.Id], token) : null;
            if (change.Photo != null)
            {
                if (photo == null) database.ProductPhotos.Add(new ProductPhoto { Product = product, Content = change.Photo });
                else photo.Content = change.Photo;
                version = Guid.NewGuid();
            }
            else
            {
                if (photo != null) database.ProductPhotos.Remove(photo);
                version = null;
            }
        }
        product.SetCatalog(category, version);
    }

    public async Task AddAsync(Product product, CancellationToken cancellationToken) =>
        await database.Products.AddAsync(product, cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try { await database.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { throw new StockConflictException(); }
    }

    public async Task SaveStockAdjustmentAsync(Product product, int stockBefore, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        database.AuditEntries.Add(new AuditEntry("Product", product.Id, $"{product.Sku} · {product.Name}",
            actorId, actorEmail, "Stock adjusted", stockBefore.ToString(), product.StockQuantity.ToString()));
        await SaveChangesAsync(cancellationToken);
    }

    public async Task SaveProductChangeAsync(Product product, string action, string oldValue, string newValue,
        string actorId, string actorEmail, CancellationToken cancellationToken)
    {
        database.AuditEntries.Add(new AuditEntry("Product", product.Id, $"{product.Sku} · {product.Name}",
            actorId, actorEmail, action, oldValue, newValue));
        await SaveChangesAsync(cancellationToken);
    }
}
