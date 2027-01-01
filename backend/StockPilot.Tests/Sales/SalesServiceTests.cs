using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Products;
using StockPilot.Application.Common;
using Moq;

namespace StockPilot.Tests.Sales;

public sealed class SalesServiceTests
{
    [Fact]
    public async Task CreateAsync_UsesCatalogPriceAndReducesStock()
    {
        var product = CreateProduct(id: 7, price: 12.50m, stock: 5);
        var repository = new FakeProductRepository(product);
        var saleRepository = new FakeSaleRepository();
        var service = new SalesService(repository, saleRepository,
                        Mock.Of<IOrderSettingsRepository>());

        var receipt = await service.CreateAsync(
            new CreateSaleCommand([new SaleLineCommand(7, 2)]), "admin-id", "admin@example.test", CancellationToken.None);

        Assert.Equal(25m, receipt.Total);
        Assert.Equal(12.50m, Assert.Single(receipt.Items).UnitPrice);
        Assert.Equal(3, product.StockQuantity);
        Assert.NotNull(saleRepository.SavedSale);
    }

    [Fact]
    public async Task CreateAsync_WhenStockIsInsufficient_DoesNotSaveSaleOrChangeStock()
    {
        var product = CreateProduct(id: 7, price: 12.50m, stock: 1);
        var repository = new FakeProductRepository(product);
        var saleRepository = new FakeSaleRepository();
        var service = new SalesService(repository, saleRepository,
                        Mock.Of<IOrderSettingsRepository>());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(
            new CreateSaleCommand([new SaleLineCommand(7, 2)]), "admin-id", "admin@example.test", CancellationToken.None));

        Assert.Equal(1, product.StockQuantity);
        Assert.Null(saleRepository.SavedSale);
    }

    [Fact]
    public async Task CreateAsync_LoadsDistinctProductsOnceAndCombinesQuantities()
    {
        var coffee = CreateProduct(7, 10m, 5);
        var tea = new Product("TEA-002", "Tea", 4m, 5, 1);
        typeof(Product).GetProperty(nameof(Product.Id))!.SetValue(tea, 8);
        var lookup = new Mock<ISaleProductLookup>(MockBehavior.Strict);
        lookup.Setup(x => x.GetByIdsAsync(
                It.Is<IReadOnlyCollection<int>>(ids =>
                    ids.Count == 2 && ids.Contains(7) && ids.Contains(8)),
                CancellationToken.None))
            .ReturnsAsync(new Dictionary<int, Product> { [8] = tea, [7] = coffee });
        var service = new SalesService(lookup.Object, new FakeSaleRepository(),
            Mock.Of<IOrderSettingsRepository>());

        var receipt = await service.CreateAsync(
            new CreateSaleCommand([new(7, 1), new(8, 1), new(7, 2)]),
            "admin-id", "admin@example.test", CancellationToken.None);

        Assert.Equal(34m, receipt.Total);
        Assert.Equal(2, receipt.Items.Count);
        Assert.Equal(3, Assert.Single(receipt.Items, item => item.Sku == coffee.Sku).Quantity);
        Assert.Equal(2, coffee.StockQuantity);
        Assert.Equal(4, tea.StockQuantity);
        lookup.Verify(x => x.GetByIdsAsync(
            It.IsAny<IReadOnlyCollection<int>>(), CancellationToken.None), Times.Once());
    }

    private static Product CreateProduct(int id, decimal price, int stock)
    {
        var product = new Product("COF-001", "House Blend", price, stock, 1);
        typeof(Product).GetProperty(nameof(Product.Id))!.SetValue(product, id);
        return product;
    }

    private sealed class FakeProductRepository(params Product[] products) : ISaleProductLookup
    {
        public Task<IReadOnlyDictionary<int, Product>> GetByIdsAsync(
            IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<int, Product>>(
                products.Where(p => ids.Contains(p.Id)).ToDictionary(p => p.Id));
    }

    private sealed class FakeSaleRepository : ISaleRepository
    {
        public Domain.Sales.Sale? SavedSale { get; private set; }

        public Task AddAndSaveAsync(Domain.Sales.Sale sale, string actorId, string actorEmail, CancellationToken cancellationToken)
        {
            SavedSale = sale;
            return Task.CompletedTask;
        }

        public Task AddCustomerOrderAndSaveAsync(Domain.Sales.Sale sale, CancellationToken cancellationToken) =>
            AddAndSaveAsync(sale, "customer-id", "customer@example.test", cancellationToken);

        public Task<PagedResult<Domain.Sales.CustomerOrder>> GetCustomerOrdersAsync(string customerId, int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null) =>
            Task.FromResult(new PagedResult<Domain.Sales.CustomerOrder>([], page, pageSize, 0));

        public Task<PagedResult<Domain.Sales.CustomerOrder>> GetAllCustomerOrdersAsync(int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null) =>
            Task.FromResult(new PagedResult<Domain.Sales.CustomerOrder>([], page, pageSize, 0));

        public Task<Domain.Sales.CustomerOrder?> GetCustomerOrderByIdAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult<Domain.Sales.CustomerOrder?>(null);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveOrderStatusChangeAsync(Domain.Sales.CustomerOrder order, string oldStatus, string actorId, string actorEmail, CancellationToken cancellationToken) => Task.CompletedTask;
    }


}
