using StockPilot.Domain.Products;

namespace StockPilot.Application.Categories;

public sealed class CategoryService(
    ICategoryRepository repository) : ICategoryService
{
    public async Task<IReadOnlyList<CategoryListItemDto>> ListAsync(
        bool isOperations,
        CancellationToken token)
    {
        var rows = await repository.ListAsync(
            includeInactiveProducts: isOperations,
            cancellationToken: token);

        return isOperations
            ? rows
            : rows.Where(c => c.Count > 0).ToArray();
    }

    public Task<CategorySaveOutcome> CreateAsync(
        string name,
        CancellationToken token)
    {
        return SaveAsync(new Category(name), token);
    }

    public async Task<CategorySaveOutcome> RenameAsync(
        int id,
        string name,
        CancellationToken token)
    {
        var category = await repository.GetByIdAsync(
            id,
            token);

        if (category is null)
        {
            return new(
                CategorySaveResult.NotFound,
                null);
        }

        category.Rename(name);

        return await SaveAsync(category, token);
    }

    public Task<CategoryDeleteResult> DeleteAsync(
        int id,
        CancellationToken token) =>
        repository.DeleteAsync(id, token);

    private async Task<CategorySaveOutcome> SaveAsync(
        Category category,
        CancellationToken token)
    {
        var result = await repository.SaveAsync(
            category,
            token);

        var dto = result == CategorySaveResult.Saved
            ? new CategoryDto(category.Id, category.Name)
            : null;

        return new(result, dto);
    }
}