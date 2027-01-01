using System.Globalization;
using Moq;
using StockPilot.Application.Shipping;
using StockPilot.Domain.Sales;

namespace StockPilot.Tests.Shipping;

public sealed class ShippingServiceTests
{
    private readonly Mock<IShippingRepository> _repository = new(MockBehavior.Strict);

    [Fact]
    public async Task GetAsync_MapsSavedRatesToDto()
    {
        var service = new ShippingService(_repository.Object);
        var rates = new ShippingRates { Standard = 4.95m, Express = 0m, FreeFrom = null };
        _repository.Setup(r => r.GetShippingRatesAsync(CancellationToken.None))
            .ReturnsAsync(rates);

        var result = await service.GetAsync(CancellationToken.None);

        Assert.Equal(new ShippingRatesDto(1, 4.95m, 0m, null), result);
    }

    [Fact]
    public async Task GetAsync_MissingSettings_ThrowsInvalidOperationException()
    {
        var service = new ShippingService(_repository.Object);
        _repository.Setup(r => r.GetShippingRatesAsync(CancellationToken.None))
            .ReturnsAsync((ShippingRates?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetAsync(CancellationToken.None));

        Assert.Equal("Shipping settings are unavailable.", error.Message);
    }

    [Fact]
    public async Task UpdateAsync_ValidBoundaries_SavesOnceAndReturnsSavedRates()
    {
        var service = new ShippingService(_repository.Object);
        using var source = new CancellationTokenSource();
        var token = source.Token;
        var command = new UpdateShippingRatesCommand(0m, null, 999999m);
        var saved = new ShippingRates { Standard = 0m, Express = null, FreeFrom = 999999m };
        _repository.Setup(r => r.SaveRatesAsync(command, token)).ReturnsAsync(saved);

        var result = await service.UpdateAsync(command, token);

        Assert.Equal(new ShippingRatesDto(1, 0m, null, 999999m), result);
        _repository.Verify(r => r.SaveRatesAsync(command, token), Times.Once());
    }

    [Theory]
    [InlineData("-0.01", "9.50", "25")]
    [InlineData("1000000", "9.50", "25")]
    [InlineData("5.001", "9.50", "25")]
    [InlineData("5", "-0.01", "25")]
    [InlineData("5", "1000000", "25")]
    [InlineData("5", "9.501", "25")]
    [InlineData("5", "9.50", "-0.01")]
    [InlineData("5", "9.50", "1000000")]
    [InlineData("5", "9.50", "25.001")]
    public async Task UpdateAsync_InvalidAmount_NeverSaves(
        string standard, string express, string freeFrom)
    {
        var service = new ShippingService(_repository.Object);
        var command = new UpdateShippingRatesCommand(
            decimal.Parse(standard, CultureInfo.InvariantCulture),
            decimal.Parse(express, CultureInfo.InvariantCulture),
            decimal.Parse(freeFrom, CultureInfo.InvariantCulture));

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.UpdateAsync(command, CancellationToken.None));

        _repository.Verify(r => r.SaveRatesAsync(
            It.IsAny<UpdateShippingRatesCommand>(),
            It.IsAny<CancellationToken>()), Times.Never());
    }
}
