using Moq;
using StockPilot.Application.Categories;
using StockPilot.Domain.Products;

namespace StockPilot.Tests.Categories;

public sealed class CategoryServiceTests : IDisposable
{
    private readonly Mock<ICategoryRepository> _repository = new(MockBehavior.Strict);
    private readonly CategoryService _service;
    private readonly CancellationTokenSource _source = new();
    private CancellationToken Token => _source.Token;

    public void Dispose() => _source.Dispose();

    public CategoryServiceTests()
    {
        _service = new CategoryService(_repository.Object);
    }

    [Fact]
    public async Task CreateAsync_ValidName_SavesNormalizedCategoryOnce()
    {
        _repository.Setup(r => r.SaveAsync(
            It.Is<Category>(c => c.Name == "Green Tea" && c.NormalizedName == "GREEN TEA"),
            Token)).ReturnsAsync(CategorySaveResult.Saved);

        var result = await _service.CreateAsync("  Green Tea  ", Token);

        Assert.Equal(CategorySaveResult.Saved, result.Result);
        Assert.Equal("Green Tea", Assert.IsType<CategoryDto>(result.Category).Name);
        _repository.Verify(r => r.SaveAsync(It.IsAny<Category>(), Token), Times.Once());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_BlankName_DoesNotSave(string name)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.CreateAsync(name, Token));

        _repository.Verify(r => r.SaveAsync(
            It.IsAny<Category>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_ReturnsConflictWithoutDto()
    {
        _repository.Setup(r => r.SaveAsync(It.IsAny<Category>(), Token))
            .ReturnsAsync(CategorySaveResult.DuplicateName);

        var result = await _service.CreateAsync("Tea", Token);

        Assert.Equal(CategorySaveResult.DuplicateName, result.Result);
        Assert.Null(result.Category);
    }

    [Fact]
    public async Task RenameAsync_MissingCategory_DoesNotSave()
    {
        _repository.Setup(r => r.GetByIdAsync(42, Token)).ReturnsAsync((Category?)null);

        var result = await _service.RenameAsync(42, "Coffee", Token);

        Assert.Equal(CategorySaveResult.NotFound, result.Result);
        Assert.Null(result.Category);
        _repository.Verify(r => r.SaveAsync(
            It.IsAny<Category>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task RenameAsync_InvalidName_PreservesOriginalAndDoesNotSave()
    {
        var category = new Category("Tea");
        _repository.Setup(r => r.GetByIdAsync(42, Token)).ReturnsAsync(category);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.RenameAsync(42, new string('a', 81), Token));

        Assert.Equal("Tea", category.Name);
        Assert.Equal("TEA", category.NormalizedName);
        _repository.Verify(r => r.SaveAsync(
            It.IsAny<Category>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Theory]
    [InlineData(CategorySaveResult.Saved)]
    [InlineData(CategorySaveResult.DuplicateName)]
    [InlineData(CategorySaveResult.NotFound)]
    public async Task RenameAsync_ExistingCategory_MapsSaveOutcome(CategorySaveResult outcome)
    {
        var category = new Category("Tea");
        _repository.Setup(r => r.GetByIdAsync(42, Token)).ReturnsAsync(category);
        _repository.Setup(r => r.SaveAsync(category, Token)).ReturnsAsync(outcome);

        var result = await _service.RenameAsync(42, " Coffee ", Token);

        Assert.Equal(outcome, result.Result);
        if (outcome == CategorySaveResult.Saved)
            Assert.Equal(new CategoryDto(category.Id, "Coffee"), result.Category);
        else
            Assert.Null(result.Category);

        _repository.Verify(r => r.SaveAsync(category, Token), Times.Once());
    }

    [Theory]
    [InlineData(CategoryDeleteResult.Deleted)]
    [InlineData(CategoryDeleteResult.NotFound)]
    [InlineData(CategoryDeleteResult.InUse)]
    public async Task DeleteAsync_ForwardsRepositoryOutcome(CategoryDeleteResult outcome)
    {
        _repository.Setup(r => r.DeleteAsync(42, Token)).ReturnsAsync(outcome);

        var result = await _service.DeleteAsync(42, Token);

        Assert.Equal(outcome, result);
        _repository.Verify(r => r.DeleteAsync(42, Token), Times.Once());
    }

    [Fact]
    public async Task ListAsync_Customer_RequestsActiveCountsAndHidesEmptyCategories()
    {
        var coffee = new CategoryListItemDto(1, "Coffee", 2);
        var tea = new CategoryListItemDto(3, "Tea", 1);
        _repository.Setup(r => r.ListAsync(false, Token))
            .ReturnsAsync(new[] { coffee, new CategoryListItemDto(2, "Mugs", 0), tea });

        var result = await _service.ListAsync(isOperations: false, token: Token);

        Assert.Equal(new[] { coffee, tea }, result);
        _repository.Verify(r => r.ListAsync(false, Token), Times.Once());
    }

    [Fact]
    public async Task ListAsync_Operations_RequestsInactiveCountsAndKeepsEmptyCategories()
    {
        var rows = new[]
        {
            new CategoryListItemDto(1, "Coffee", 4),
            new CategoryListItemDto(2, "Mugs", 0)
        };
        _repository.Setup(r => r.ListAsync(true, Token)).ReturnsAsync(rows);

        var result = await _service.ListAsync(isOperations: true, token: Token);

        Assert.Equal(rows, result);
        _repository.Verify(r => r.ListAsync(true, Token), Times.Once());
    }
}
