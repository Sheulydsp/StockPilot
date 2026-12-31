using StockPilot.Application.Products;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Sales;
using StockPilot.Domain.Products;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Sales;

public sealed class ConcurrentCouponTests
{
    [Fact]
    public async Task LastCouponUse_StaleCheckoutCannotCommit()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseSqlite(connection).Options;

        var coffee = new Product("COF-001", "Coffee", 50m, 10, 2);
        var tea = new Product("TEA-001", "Tea", 50m, 10, 2);

        await using (var setup = new InventoryDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
            setup.Products.AddRange(coffee, tea);
            setup.Coupons.Add(new Coupon
            {
                Code = "LAST20",
                Percentage = true,
                Value = 20m,
                UsageLimit = 1
            });
            await setup.SaveChangesAsync();
        }

        await using var first = new InventoryDbContext(options);
        await using var second = new InventoryDbContext(options);

        // Both checkouts see the last use before either saves.
        var firstCoupon = await first.Coupons.SingleAsync();
        var secondCoupon = await second.Coupons.SingleAsync();
        Assert.Equal(0, firstCoupon.Uses);
        Assert.Equal(0, secondCoupon.Uses);

        // Different products isolate the coupon conflict from stock conflicts.
        await Checkout(first, coffee.Id, "alice");
        await Assert.ThrowsAsync<StockConflictException>(
            () => Checkout(second, tea.Id, "bob"));

        // Read committed state without reusing either change tracker.
        await using var verify = new InventoryDbContext(options);
        Assert.Equal(1, (await verify.Coupons.SingleAsync()).Uses);
        Assert.Equal(1, await verify.Sales.CountAsync());
        Assert.Equal(1, await verify.CustomerOrders.CountAsync());
        Assert.Equal(9, (await verify.Products.SingleAsync(p => p.Id == coffee.Id)).StockQuantity);
        Assert.Equal(10, (await verify.Products.SingleAsync(p => p.Id == tea.Id)).StockQuantity);
    }

    private static Task<CustomerOrderDto> Checkout(
        InventoryDbContext db, int productId, string customerId)
    {
        var service = new SalesService(
            new ProductRepository(db),
            new SaleRepository(db),
            new OrderSettingsRepository(db));

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(productId, 1)],
            "Test Customer", "1 Main Street", "Oslo", "0001",
            CouponCode: "LAST20", ExpectedTotal: 40m);

        return service.PlaceCustomerOrderAsync(
            command, customerId, $"{customerId}@example.test", CancellationToken.None);
    }
}
