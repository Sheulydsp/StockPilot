using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Application.Categories;
using StockPilot.Domain.Products;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Tests.Api;

namespace StockPilot.Tests.Categories;

public sealed class CategoryRepositoryTests
{
    [Fact]
    public async Task DuplicateCreateAndRename_PreserveSavedRowsAndAllowFurtherWrites()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        await using var scope =
            factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<InventoryDbContext>();

        var repo = new CategoryRepository(db);

        // Create the first category
        var tea = new Category("Tea");

        Assert.Equal(
            CategorySaveResult.Saved,
            await repo.SaveAsync(tea, default));

        Assert.True(tea.Id > 0);

        // Attempt to create a duplicate category
        Assert.Equal(
            CategorySaveResult.DuplicateName,
            await repo.SaveAsync(
                new Category(" TEA "),
                default));

        // Verify that further writes are still possible
        var coffee = new Category("Coffee");

        Assert.Equal(
            CategorySaveResult.Saved,
            await repo.SaveAsync(coffee, default));

        // Attempt to rename Coffee to an existing category
        coffee.Rename("tea");

        Assert.Equal(
            CategorySaveResult.DuplicateName,
            await repo.SaveAsync(coffee, default));

        // Verify failed changes are no longer pending
        await db.SaveChangesAsync();

        // Retrieve the original category
        var original = await repo.GetByIdAsync(
            coffee.Id,
            default);

        Assert.Equal("Coffee", original!.Name);

        // Verify a valid rename still works
        original.Rename("Espresso");

        Assert.Equal(
            CategorySaveResult.Saved,
            await repo.SaveAsync(original, default));

        // Clear tracked entities before reading again
        db.ChangeTracker.Clear();

        Assert.Equal(
            "Espresso",
            (await repo.GetByIdAsync(
                coffee.Id,
                default))!.Name);
    }

    [Fact]
    public async Task InactiveProduct_IsCountedOnlyForOperationsAndBlocksDeletion()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        await using var scope =
            factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<InventoryDbContext>();

        var repo = new CategoryRepository(db);

        // Create a category
        var category = new Category("Mugs");

        await repo.SaveAsync(category, default);

        // Create a product and assign its category
        var product = new Product(
            "TEST-MUG",
            "Mug",
            5m,
            2,
            1);

        product.SetCatalog(category, null);

        // Deactivate the product
        product.SetActive(false);

        db.Products.Add(product);

        await db.SaveChangesAsync();

        // Customers should see zero active products
        Assert.Equal(
            0,
            Assert.Single(
                await repo.ListAsync(false, default),
                c => c.Id == category.Id).Count);

        // Operations staff should see inactive products
        Assert.Equal(
            1,
            Assert.Single(
                await repo.ListAsync(true, default),
                c => c.Id == category.Id).Count);

        // Deletion must be blocked
        Assert.Equal(
            CategoryDeleteResult.InUse,
            await repo.DeleteAsync(
                category.Id,
                default));

        // Remove the category assignment
        product.SetCatalog(null, null);

        await db.SaveChangesAsync();

        // Deletion should now succeed
        Assert.Equal(
            CategoryDeleteResult.Deleted,
            await repo.DeleteAsync(
                category.Id,
                default));

        // Deleting the same category again
        Assert.Equal(
            CategoryDeleteResult.NotFound,
            await repo.DeleteAsync(
                category.Id,
                default));
    }

    [Fact]
    public async Task RenameAfterConcurrentDelete_ReturnsNotFound()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();

        await using var scope =
            factory.Services.CreateAsyncScope();

        var db = scope.ServiceProvider
            .GetRequiredService<InventoryDbContext>();

        var repo = new CategoryRepository(db);

        // Create and save a category
        var category = new Category("Tea");

        await repo.SaveAsync(category, default);

        // Simulate another request deleting the category
        await db.Categories
            .Where(c => c.Id == category.Id)
            .ExecuteDeleteAsync();

        // Attempt to rename the previously loaded category
        category.Rename("Coffee");

        // The database record no longer exists
        Assert.Equal(
            CategorySaveResult.NotFound,
            await repo.SaveAsync(
                category,
                default));
    }
}