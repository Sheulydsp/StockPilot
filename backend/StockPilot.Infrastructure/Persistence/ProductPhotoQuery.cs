using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Products;

namespace StockPilot.Infrastructure.Persistence;

public sealed class ProductPhotoQuery(InventoryDbContext db) : IProductPhotoQuery
{
    public Task<byte[]?> GetAsync(
        int productId,
        Guid version,
        bool includeInactive,
        CancellationToken token)
    {
        return db.ProductPhotos
            .Where(p => p.ProductId == productId &&
                        p.Product.PhotoVersion == version &&
                        (includeInactive || p.Product.IsActive))
            .Select(p => p.Content)
            .SingleOrDefaultAsync(token);
    }
}
