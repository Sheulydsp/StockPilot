using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Coupons;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed class CouponRepository(
    InventoryDbContext db) : ICouponRepository
{
    public async Task<IReadOnlyList<CouponDto>> ListAsync(
        CancellationToken cancellationToken) =>
        await db.Coupons
            .AsNoTracking()
            .OrderBy(c => c.Code)
            .Select(c => new CouponDto(
                c.Code,
                c.Percentage,
                c.Value,
                c.Minimum,
                c.ExpiresUtc,
                c.UsageLimit,
                c.Uses,
                c.Active))
            .ToListAsync(cancellationToken);

    public async Task<bool> TryCreateAsync(
        Coupon coupon,
        CancellationToken cancellationToken)
    {
        // PostgreSQL uses the inventory schema.
        // SQLite has no schemas.
        const string insert = """
            ("Code", "Percentage", "Value", "Minimum",
             "ExpiresUtc", "UsageLimit", "Uses", "Active")
            VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7})
            ON CONFLICT ("Code") DO NOTHING
            """;

        var sql = db.Database.IsNpgsql()
            ? "INSERT INTO \"inventory\".\"Coupons\" " + insert
            : "INSERT INTO \"Coupons\" " + insert;

        // EF Core binds the values as parameters.
        object?[] values =
        [
            coupon.Code,
            coupon.Percentage,
            coupon.Value,
            coupon.Minimum,
            coupon.ExpiresUtc,
            coupon.UsageLimit,
            coupon.Uses,
            coupon.Active
        ];

        var command = System.Runtime.CompilerServices
            .FormattableStringFactory.Create(sql, values);

        var inserted = await db.Database.ExecuteSqlAsync(
            command,
            cancellationToken);

        return inserted == 1;
    }

    public async Task<bool> TrySetActiveAsync(
        string code,
        bool active,
        CancellationToken cancellationToken)
    {
        var matched = await db.Coupons
            .Where(c => c.Code == code)
            .ExecuteUpdateAsync(
                s => s.SetProperty(c => c.Active, active),
                cancellationToken);

        return matched == 1;
    }
}