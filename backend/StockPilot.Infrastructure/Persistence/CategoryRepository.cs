using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using StockPilot.Application.Categories;
using StockPilot.Domain.Products;

namespace StockPilot.Infrastructure.Persistence;

public sealed class CategoryRepository(
    InventoryDbContext db) : ICategoryRepository
{
    // Retrieve categories and product counts
    public async Task<IReadOnlyList<CategoryListItemDto>> ListAsync(
        bool includeInactiveProducts,
        CancellationToken cancellationToken)
    {
        return await db.Categories
            .OrderBy(c => c.Name)
            .Select(c => new CategoryListItemDto(
                c.Id,
                c.Name,
                db.Products.Count(p =>
                    p.CategoryId == c.Id &&
                    (includeInactiveProducts || p.IsActive))))
            .ToListAsync(cancellationToken);
    }

    // Retrieve an existing category for modification
    public Task<Category?> GetByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        return db.Categories
            .SingleOrDefaultAsync(
                c => c.Id == id,
                cancellationToken);
    }

    // Create or update a category
    public async Task<CategorySaveResult> SaveAsync(
        Category category,
        CancellationToken cancellationToken)
    {
        if (category.Id == 0)
        {
            db.Categories.Add(category);
        }
        else if (db.Entry(category).State == EntityState.Detached)
        {
            db.Categories.Update(category);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return CategorySaveResult.Saved;
        }
        catch (DbUpdateConcurrencyException ex)
            when (OnlyCategory(ex, category))
        {
            db.Entry(category).State = EntityState.Detached;

            return CategorySaveResult.NotFound;
        }
        catch (DbUpdateException ex)
            when (OnlyCategory(ex, category) && IsDuplicate(ex))
        {
            db.Entry(category).State = EntityState.Detached;

            return CategorySaveResult.DuplicateName;
        }
    }

    // Delete a category if no products reference it
    public async Task<CategoryDeleteResult> DeleteAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var category = await GetByIdAsync(
            id,
            cancellationToken);

        if (category is null)
        {
            return CategoryDeleteResult.NotFound;
        }

        // Check both active and inactive products
        if (await db.Products.AnyAsync(
            p => p.CategoryId == id,
            cancellationToken))
        {
            return CategoryDeleteResult.InUse;
        }

        db.Categories.Remove(category);

        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return CategoryDeleteResult.Deleted;
        }
        catch (DbUpdateConcurrencyException ex)
            when (OnlyCategory(ex, category))
        {
            db.Entry(category).State = EntityState.Detached;

            return CategoryDeleteResult.NotFound;
        }
        catch (DbUpdateException ex)
            when (OnlyCategory(ex, category) && IsReferenced(ex))
        {
            // A product may have been assigned after our initial check
            db.Entry(category).State = EntityState.Unchanged;

            return CategoryDeleteResult.InUse;
        }
    }

    // Ensure the exception belongs to this category
    private static bool OnlyCategory(
        DbUpdateException ex,
        Category category)
    {
        return ex.Entries.Count == 1 &&
               ReferenceEquals(
                   ex.Entries[0].Entity,
                   category);
    }

    // Handle duplicate category names
    private bool IsDuplicate(DbUpdateException ex)
    {
        return ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_Categories_NormalizedName"
        }
        || MatchesSqlite(
            ex,
            "UNIQUE constraint failed: Categories.NormalizedName");
    }

    // Handle foreign key constraint violations
    private bool IsReferenced(DbUpdateException ex)
    {
        return ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "FK_Products_Categories_CategoryId"
        }
        || MatchesSqlite(
            ex,
            "FOREIGN KEY constraint failed");
    }

    // Infrastructure does not directly reference the SQLite provider
    private bool MatchesSqlite(
        DbUpdateException ex,
        string detail)
    {
        return db.Database.ProviderName ==
                   "Microsoft.EntityFrameworkCore.Sqlite" &&
               ex.InnerException is DbException error &&
               error.Message.Contains(
                   detail,
                   StringComparison.Ordinal);
    }
}