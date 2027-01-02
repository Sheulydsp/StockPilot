using StockPilot.Domain.Products;

namespace StockPilot.Application.Categories;

public enum CategorySaveResult
{
    Saved,
    DuplicateName,
    NotFound
}

public enum CategoryDeleteResult
{
    Deleted,
    NotFound,
    InUse
}

public interface ICategoryRepository
{
    Task<IReadOnlyList<CategoryListItemDto>> ListAsync(
        bool includeInactiveProducts,
        CancellationToken cancellationToken);

    Task<Category?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken);

    Task<CategorySaveResult> SaveAsync(
        Category category,
        CancellationToken cancellationToken);

    Task<CategoryDeleteResult> DeleteAsync(
        int id,
        CancellationToken cancellationToken);
}