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

    private static Product CreateProduct(int id, decimal price, int stock)
    {
        var product = new Product("COF-001", "House Blend", price, stock, 1);
        typeof(Product).GetProperty(nameof(Product.Id))!.SetValue(product, id);
        return product;
    }

    private sealed class FakeProductRepository(params Product[] initialProducts) : IProductRepository
    {
        private readonly List<Product> _products = [.. initialProducts];

        public Task ApplyCatalogAsync(Product product, CatalogChange change, CancellationToken token) => throw new NotSupportedException();
        public Task<PagedResult<Product>> GetPageAsync(int page, int pageSize, string? search, string sortBy, bool descending, bool includeInactive, CancellationToken cancellationToken, CatalogFilter? filter = null)
        {
            var matches = _products.Where(product => string.IsNullOrWhiteSpace(search)
                || product.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || product.Sku.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
            return Task.FromResult(new PagedResult<Product>(matches.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), page, pageSize, matches.Length));
        }

        public Task<InventorySummaryDto> GetSummaryAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new InventorySummaryDto(_products.Count, _products.Sum(product => product.StockQuantity), _products.Count(product => product.IsLowStock)));

        public Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
            Task.FromResult(_products.SingleOrDefault(product => product.Id == id));

        public Task<bool> SkuExistsAsync(string sku, int? exceptProductId, CancellationToken cancellationToken) =>
            Task.FromResult(_products.Any(product => product.Sku == sku.Trim().ToUpperInvariant()
                && (!exceptProductId.HasValue || product.Id != exceptProductId.Value)));

        public Task AddAsync(Product product, CancellationToken cancellationToken)
        {
            _products.Add(product);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveStockAdjustmentAsync(Product product, int stockBefore, string actorId, string actorEmail, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SaveProductChangeAsync(Product product, string action, string oldValue, string newValue, string actorId, string actorEmail, CancellationToken cancellationToken) => Task.CompletedTask;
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
