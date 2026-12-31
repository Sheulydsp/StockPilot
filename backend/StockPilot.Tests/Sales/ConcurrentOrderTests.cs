using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Products;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Application.Common;

namespace StockPilot.Tests.Sales;

public sealed class ConcurrentOrderTests
{
    [Fact]
    public async Task PlaceCustomerOrder_WhenTwoCustomersBuyLastItem_OnlyOneOrderIsCommitted()
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = $"stockpilot-concurrency-{Guid.NewGuid():N}",
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
            DefaultTimeout = 30
        }.ToString();

        await using var keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();
        var options = new DbContextOptionsBuilder<InventoryDbContext>().UseSqlite(connectionString).Options;

        await using (var setup = new InventoryDbContext(options))
        {
            await setup.Database.EnsureCreatedAsync();
            setup.Products.Add(new Product("RACE-001", "Concurrency Test Product", 1m, 1, 1));
            await setup.SaveChangesAsync();
        }

        await using var firstContext = new InventoryDbContext(options);
        await using var secondContext = new InventoryDbContext(options);
        var bothReadStock = new TwoPartyReadBarrier();
        var firstService = new SalesService(
    new ReadBarrierProductRepository(
        new ProductRepository(firstContext),
        bothReadStock),
    new SaleRepository(firstContext),
    new OrderSettingsRepository(firstContext));

        var secondService = new SalesService(
            new ReadBarrierProductRepository(
                new ProductRepository(secondContext),
                bothReadStock),
            new SaleRepository(secondContext),
            new OrderSettingsRepository(secondContext));

        var firstOrder = TryPlaceOrderAsync(firstService, "customer-one");
        var secondOrder = TryPlaceOrderAsync(secondService, "customer-two");
        var outcomes = await Task.WhenAll(firstOrder, secondOrder);

        Assert.Equal(1, outcomes.Count(succeeded => succeeded));

        await using var verify = new InventoryDbContext(options);
        Assert.Equal(0, (await verify.Products.SingleAsync()).StockQuantity);
        Assert.Equal(1, await verify.Sales.CountAsync());
        Assert.Equal(1, await verify.CustomerOrders.CountAsync());
    }

    private static async Task<bool> TryPlaceOrderAsync(ISalesService service, string customerId)
    {
        try
        {
            await service.PlaceCustomerOrderAsync(
                new PlaceCustomerOrderCommand([new SaleLineCommand(1, 1)], "Test Customer", "1 Main Street", "Oslo", "0001"),
                customerId, $"{customerId}@example.test", CancellationToken.None);
            return true;
        }
        catch (StockConflictException)
        {
            return false;
        }
    }

    private sealed class TwoPartyReadBarrier
    {
        private int _arrivals;
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task WaitUntilBothReadAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref _arrivals) == 2) _released.TrySetResult();
            await _released.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
    }

    private sealed class ReadBarrierProductRepository(IProductRepository inner, TwoPartyReadBarrier barrier) : IProductRepository
    {
        public Task ApplyCatalogAsync(Product product, CatalogChange change, CancellationToken token) => inner.ApplyCatalogAsync(product, change, token);
        public Task<PagedResult<Product>> GetPageAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null) => inner.GetPageAsync(page, pageSize, search, sortBy, descending, includeInactive, cancellationToken, filter);
        public Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken) => inner.GetSummaryAsync(cancellationToken);
        public async Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken)
        {
            var product = await inner.GetByIdAsync(id, cancellationToken);
            if (product is not null) await barrier.WaitUntilBothReadAsync(cancellationToken);
            return product;
        }
        public Task<bool> SkuExistsAsync(string sku, int? exceptProductId, CancellationToken cancellationToken) => inner.SkuExistsAsync(sku, exceptProductId, cancellationToken);
        public Task AddAsync(Product product, CancellationToken cancellationToken) => inner.AddAsync(product, cancellationToken);
        public Task SaveChangesAsync(CancellationToken cancellationToken) => inner.SaveChangesAsync(cancellationToken);
        public Task SaveStockAdjustmentAsync(Product product, int stockBefore, string actorId, string actorEmail, CancellationToken cancellationToken) => inner.SaveStockAdjustmentAsync(product, stockBefore, actorId, actorEmail, cancellationToken);
        public Task SaveProductChangeAsync(Product product, string action, string oldValue, string newValue, string actorId, string actorEmail, CancellationToken cancellationToken) => inner.SaveProductChangeAsync(product, action, oldValue, newValue, actorId, actorEmail, cancellationToken);
    }
}
