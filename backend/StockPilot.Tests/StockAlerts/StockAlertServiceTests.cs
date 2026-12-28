using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.Interfaces;
using StockPilot.Application.StockAlerts.Models;
using StockPilot.Application.StockAlerts.Services;

namespace StockPilot.Tests.StockAlerts;

public sealed class StockAlertServiceTests
{
    [Fact]
    public async Task GetAlertsAsync_WhenStockIsZero_ReturnsZeroDaysLeft()
    {
        // Arrange
        var repository = new FakeStockAlertRepository(
            new StockAlertData(
                1, "Coffee", "COF-001",
                0, 10, 60, 0,
                null, null, 5m));

        var service = new StockAlertService(repository);

        // Act
        var result = await service.GetAlertsAsync(
            1, 10, null, null, null,
            CancellationToken.None);

        // Assert
        var alert = Assert.Single(result.Items);

        Assert.Equal(0m, alert.DaysLeft);
    }

    private sealed class FakeStockAlertRepository
        : IStockAlertRepository
    {
        private readonly StockAlertData[] _items;

        public FakeStockAlertRepository(
            params StockAlertData[] items)
        {
            _items = items;
        }

        public Task<PagedResult<StockAlertData>> GetAlertsAsync(
            int page,
            int pageSize,
            string? search,
            string? status,
            int? productId,
            DateTime since,
            CancellationToken cancellationToken)
        {
            var result = new PagedResult<StockAlertData>(
                _items,
                page,
                pageSize,
                _items.Length);

            return Task.FromResult(result);
        }
    }

    [Theory]
    [InlineData(10, 60, 5)]
    [InlineData(20, 60, 10)]
    [InlineData(30, 30, 30)]
    [InlineData(5, 30, 5)]
    [InlineData(100, 50, 60)]
    public async Task GetAlertsAsync_CalculatesDaysLeftCorrectly(
    int stockQuantity,
    long sold,
    int expectedDaysLeft)
    {
        // Arrange
        var repository = new FakeStockAlertRepository(
            new StockAlertData(
                1, "Coffee", "COF-001",
                stockQuantity, 10, sold, 0,
                null, null, 5m));

        var service = new StockAlertService(repository);

        // Act
        var result = await service.GetAlertsAsync(
            1, 10, null, null, null,
            CancellationToken.None);

        // Assert
        var alert = Assert.Single(result.Items);

        Assert.Equal((decimal)expectedDaysLeft, alert.DaysLeft);
    }

    [Fact]
    public async Task GetAlertsAsync_WhenNoSales_ReturnsNullDaysLeft()
    {
        // Arrange
        var repository = new FakeStockAlertRepository(
            new StockAlertData(
                1, "Coffee", "COF-001",
                10, 15, 0, 0,
                null, null, 5m));

        var service = new StockAlertService(repository);

        // Act
        var result = await service.GetAlertsAsync(
            1, 10, null, null, null,
            CancellationToken.None);

        // Assert
        var alert = Assert.Single(result.Items);

        Assert.Null(alert.DaysLeft);
    }

    [Theory]
    [InlineData(10, 15, 60, 5, 60)]
    [InlineData(5, 10, 20, 0, 25)]
    [InlineData(10, 10, 30, 30, 0)]
    [InlineData(5, 10, 20, 50, 0)]
    [InlineData(0, 10, 0, 0, 11)]
    [InlineData(0, 5, 10, 0, 15)]
    public async Task GetAlertsAsync_CalculatesSuggestedQuantityCorrectly(
    int stockQuantity,
    int reorderLevel,
    long sold,
    long incoming,
    long expectedSuggested)
    {
        // Arrange
        var repository = new FakeStockAlertRepository(
            new StockAlertData(
                1, "Coffee", "COF-001",
                stockQuantity, reorderLevel,
                sold, incoming,
                null, null, 5m));

        var service = new StockAlertService(repository);

        // Act
        var result = await service.GetAlertsAsync(
            1, 10, null, null, null,
            CancellationToken.None);

        // Assert
        var alert = Assert.Single(result.Items);

        Assert.Equal(expectedSuggested, alert.Suggested);
    }

    [Fact]
    public async Task GetAlertsAsync_WhenNoProducts_ReturnsEmptyResult()
    {
        // Arrange
        var repository = new FakeStockAlertRepository();

        var service = new StockAlertService(repository);

        // Act
        var result = await service.GetAlertsAsync(
            1, 10, null, null, null,
            CancellationToken.None);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
    }
}