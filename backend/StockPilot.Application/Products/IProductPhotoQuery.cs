namespace StockPilot.Application.Products;

public interface IProductPhotoQuery
{
    Task<byte[]?> GetAsync(
        int productId,
        Guid version,
        bool includeInactive,
        CancellationToken token);
}