using StockPilot.Domain.Products;

namespace StockPilot.Application.Products;

public interface ISaleProductLookup
{
    Task<IReadOnlyDictionary<int, Product>> GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken);
}