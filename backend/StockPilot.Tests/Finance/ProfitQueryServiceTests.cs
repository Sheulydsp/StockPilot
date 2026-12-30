using Moq;
using StockPilot.Application.Finance;
using StockPilot.Application.Finance.Interfaces;
using StockPilot.Application.Finance.Models;
using StockPilot.Application.Finance.Queries;

namespace StockPilot.Tests.Finance;

public sealed class ProfitQueryServiceTests
{
    private readonly Mock<IProfitReadRepository> _repository;
    private readonly ProfitQueryService _service;

    public ProfitQueryServiceTests()
    {
        _repository = new Mock<IProfitReadRepository>();

        _service = new ProfitQueryService(
            _repository.Object);
    }

    [Fact]
    public async Task GetProfitReportAsync_InvalidDateRange_ThrowsArgumentException()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 31);
        var to = new DateOnly(2026, 12, 1);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.GetProfitReportAsync(
                from,
                to,
                CancellationToken.None));

        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetProfitReportAsync_ExcessiveDateRange_ThrowsArgumentException()
    {
        // Arrange
        var from = new DateOnly(2010, 1, 1);
        var to = new DateOnly(2026, 12, 31);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => _service.GetProfitReportAsync(
                from,
                to,
                CancellationToken.None));

        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetProfitReportAsync_ValidData_CalculatesProfitCorrectly()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        CostLine[] lines =
        [
            new CostLine(
                1, from, "ORD-001", "COF-001",
                "Coffee", 10, 0, 0, 20m, 10m)
        ];

        ExpenseRow[] expenses =
        [
            new ExpenseRow(1, from, "Electricity", 30m)
        ];

        _repository
            .Setup(r => r.GetPeriodDataAsync(
                from,
                to,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((lines, expenses));

        _repository
            .Setup(r => r.GetProductCostsAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ProductCost>());

        // Act
        var report = await _service.GetProfitReportAsync(
            from,
            to,
            CancellationToken.None);

        // Assert
        Assert.Equal(200m, report.Totals.Revenue);
        Assert.Equal(100m, report.Totals.Cogs);
        Assert.Equal(100m, report.Totals.GrossProfit);
        Assert.Equal(70m, report.Totals.NetProfit);
        Assert.Equal(35m, report.Totals.NetMargin);
    }

    [Fact]
    public async Task GetProfitReportAsync_MissingCost_ReturnsNullProfit()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        CostLine[] lines =
        [
            new CostLine(
            1, from, "ORD-001", "COF-001",
            "Coffee", 10, 0, 0, 20m, null)
        ];

        _repository
            .Setup(r => r.GetPeriodDataAsync(
                from, to, It.IsAny<CancellationToken>()))
            .ReturnsAsync((lines, Array.Empty<ExpenseRow>()));

        _repository
            .Setup(r => r.GetProductCostsAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<ProductCost>());

        // Act
        var report = await _service.GetProfitReportAsync(
            from, to, CancellationToken.None);

        // Assert
        Assert.Equal(200m, report.Totals.Revenue);
        Assert.Equal(1, report.Totals.MissingCosts);
        Assert.Null(report.Totals.Cogs);
        Assert.Null(report.Totals.GrossProfit);
        Assert.Null(report.Totals.NetProfit);
        Assert.Null(report.Totals.NetMargin);
    }

    [Fact]
    public async Task GetOverviewAsync_ValidProducts_CalculatesInventoryValue()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        InventorySnapshot[] products =
        [
            new(10, 5, 5m),
        new(20, 5, 3m),
        new(15, 5, 4m)
        ];

        SetupOverview(from, to, products, []);

        // Act
        var result = await _service.GetOverviewAsync(
            from, to, CancellationToken.None);

        // Assert
        Assert.Equal(170m, result.Inventory);
        Assert.Equal(0, result.Missing);
        Assert.Equal(3, result.Healthy);
        Assert.Equal(0, result.Low);
        Assert.Equal(0, result.OutOfStock);
    }

    [Fact]
    public async Task GetOverviewAsync_MissingUnitCost_ReturnsNullInventory()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 31);

        InventorySnapshot[] products =
        [
            new(10, 5, 5m),
        new(20, 5, null),
        new(15, 5, 4m)
        ];

        SetupOverview(from, to, products, []);

        // Act
        var result = await _service.GetOverviewAsync(
            from, to, CancellationToken.None);

        // Assert
        Assert.Null(result.Inventory);
        Assert.Equal(1, result.Missing);
    }

    private void SetupOverview(
    DateOnly from,
    DateOnly to,
    InventorySnapshot[] products,
    CostLine[] lines)
    {
        var days = to.DayNumber - from.DayNumber + 1;

        var overview = new ProfitQueryData(
            products,
            [],
            [],
            0,
            0,
            0);

        _repository
            .Setup(r => r.GetPeriodDataAsync(
                from.AddDays(-days),
                to,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((lines, Array.Empty<ExpenseRow>()));

        _repository
            .Setup(r => r.GetOverviewDataAsync(
                from,
                to,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(overview);
    }

    [Fact]
    public async Task GetOverviewAsync_ComparesCurrentAndPreviousRevenue()
    {
        // Arrange
        var from = new DateOnly(2026, 12, 8);
        var to = new DateOnly(2026, 12, 14);

        CostLine[] lines =
        [
            new CostLine(
            1, new DateOnly(2026, 12, 5),
            "ORD-001", "COF-001",
            "Coffee", 5, 0, 0, 20m, 10m),

        new CostLine(
            2, new DateOnly(2026, 12, 10),
            "ORD-002", "COF-001",
            "Coffee", 10, 0, 0, 20m, 10m)
        ];

        SetupOverview(from, to, [], lines);

        // Act
        var result = await _service.GetOverviewAsync(
            from, to, CancellationToken.None);

        // Assert
        Assert.Equal(200m, result.Totals.Revenue);
        Assert.Equal(100m, result.Previous.Revenue);

        Assert.Equal(1, result.Orders);
        Assert.Equal(1, result.PreviousOrders);

        _repository.Verify(r => r.GetPeriodDataAsync(
            new DateOnly(2026, 12, 1),
            to,
            It.IsAny<CancellationToken>()),
            Times.Once());
    }
}