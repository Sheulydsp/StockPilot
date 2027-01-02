namespace StockPilot.Application.Categories;

public sealed record CategorySaveOutcome(
    CategorySaveResult Result,
    CategoryDto? Category);

public interface ICategoryService
{
    Task<IReadOnlyList<CategoryListItemDto>> ListAsync(
        bool isOperations,
        CancellationToken token);

    Task<CategorySaveOutcome> CreateAsync(
        string name,
        CancellationToken token);

    Task<CategorySaveOutcome> RenameAsync(
        int id,
        string name,
        CancellationToken token);

    Task<CategoryDeleteResult> DeleteAsync(
        int id,
        CancellationToken token);
}