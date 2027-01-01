using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Tests.Api;

namespace StockPilot.Tests.Coupons;

public class CouponRepositoryTests
{
    [Fact]
    public async Task DuplicateCode_PreservesOriginalCoupon_AndContextRemainsUsable()
    {
        using var factory = new StockPilotApiFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var repository = new CouponRepository(db);

        Assert.True(await repository.TryCreateAsync(new Coupon { Code = "SAVE", Value = 5m }, default));
        Assert.False(await repository.TryCreateAsync(new Coupon { Code = "SAVE", Value = 9m }, default));
        await db.SaveChangesAsync();

        var row = Assert.Single(await repository.ListAsync(default), c => c.Code == "SAVE");
        Assert.Equal(5m, row.Value);
        Assert.Null(row.ExpiresUtc);
        Assert.Null(row.UsageLimit);
    }

    [Fact]
    public async Task List_ReturnsCouponsByCodeWithDetails()
    {
        using var factory = new StockPilotApiFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var repository = new CouponRepository(db);
        var expires = new DateTime(2035, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await repository.TryCreateAsync(new Coupon { Code = "ZED", Value = 2m }, default);
        await repository.TryCreateAsync(new Coupon
        {
            Code = "ABC",
            Percentage = true,
            Value = 12.5m,
            Minimum = 20m,
            ExpiresUtc = expires,
            UsageLimit = 3
        }, default);

        var rows = await repository.ListAsync(default);
        Assert.Equal(new[] { "ABC", "ZED" }, rows.Select(c => c.Code));
        Assert.Equal(new StockPilot.Application.Coupons.CouponDto(
            "ABC", true, 12.5m, 20m, expires, 3, 0, true), rows[0]);
    }

    [Fact]
    public async Task SetActive_RepeatedRequestSucceeds_AndMissingCodeReturnsFalse()
    {
        using var factory = new StockPilotApiFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var repository = new CouponRepository(db);
        await repository.TryCreateAsync(new Coupon { Code = "DEAL", Value = 5m }, default);

        Assert.True(await repository.TrySetActiveAsync("DEAL", false, default));
        Assert.True(await repository.TrySetActiveAsync("DEAL", false, default));
        Assert.False(await repository.TrySetActiveAsync("MISSING", true, default));
        Assert.False((await db.Coupons.AsNoTracking().SingleAsync(c => c.Code == "DEAL")).Active);
    }
}
