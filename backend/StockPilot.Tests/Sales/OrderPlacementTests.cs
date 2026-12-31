using Moq;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using StockPilot.Domain.Products;

namespace StockPilot.Tests.Sales;

public sealed class OrderPlacementTests
{
    private readonly Mock<IProductRepository> _products =
        new(MockBehavior.Strict);

    private readonly Mock<ISaleRepository> _sales =
        new(MockBehavior.Strict);

    private readonly Mock<IOrderSettingsRepository> _settings =
        new(MockBehavior.Strict);

    private SalesService CreateService()
    {
        return new SalesService(
            _products.Object,
            _sales.Object,
            _settings.Object);
    }

    private static Product CreateProduct()
    {
        var product = new Product(
            "COF-001",
            "House Blend Coffee",
            50m,
            10,
            2);

        typeof(Product)
            .GetProperty(nameof(Product.Id))!
            .SetValue(product, 1);

        return product;
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_UnknownCoupon_ThrowsArgumentException()
    {
        // Arrange
        var service = CreateService();

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 1)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: " save20 ");

        _settings
            .Setup(x => x.GetCouponByCodeAsync(
                "SAVE20",
                CancellationToken.None))
            .ReturnsAsync((Coupon?)null);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal("Unknown coupon code.", exception.Message);

        _settings.Verify(
            x => x.GetCouponByCodeAsync(
                "SAVE20",
                CancellationToken.None),
            Times.Once());

        _settings.Verify(
            x => x.GetShippingRatesAsync(
                It.IsAny<CancellationToken>()),
            Times.Never());

        _sales.VerifyNoOtherCalls();
        _products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_MissingShippingSettings_ThrowsInvalidOperationException()
    {
        // Arrange
        var service = CreateService();

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 1)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001");

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync((ShippingRates?)null);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(
            "Shipping settings are unavailable.",
            exception.Message);

        _settings.Verify(
            x => x.GetShippingRatesAsync(
                CancellationToken.None),
            Times.Once());

        _settings.Verify(
            x => x.GetCouponByCodeAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never());

        _sales.VerifyNoOtherCalls();
        _products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_ValidOrder_ReducesStockAndSavesOrder()
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        var rates = new ShippingRates
        {
            Standard = 5m,
            Express = 12m
        };

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ExpectedShippingFee: 5m);

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(rates);

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        _sales
            .Setup(x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                CancellationToken.None))
            .Returns(Task.CompletedTask);

        // Act
        var result = await service.PlaceCustomerOrderAsync(
            command,
            "customer-1",
            "customer@example.com",
            CancellationToken.None);

        // Assert
        Assert.Equal(105m, result.Total);
        Assert.Equal(5m, result.ShippingFee);
        Assert.Equal("Standard", result.ShippingMethod);
        Assert.Equal("Placed", result.Status);
        Assert.Equal(8, product.StockQuantity);
        Assert.Equal(0m, result.Discount);
        Assert.Null(result.CouponCode);

        var item = Assert.Single(result.Items);

        Assert.Equal(2, item.Quantity);
        Assert.Equal(50m, item.UnitPrice);
        Assert.Equal(100m, item.LineTotal);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                CancellationToken.None),
            Times.Once());

        _settings.Verify(
            x => x.GetCouponByCodeAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Theory]
    [InlineData(true, 20, 20, 80, 85)]
    [InlineData(false, 15, 15, 85, 90)]
    public async Task PlaceCustomerOrderAsync_ValidCoupon_AppliesDiscountAndSavesOrder(
    bool percentage,
    int couponValue,
    int expectedDiscount,
    int expectedMerchandiseTotal,
    int expectedFinalTotal)
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        var coupon = new Coupon
        {
            Code = "SAVE",
            Percentage = percentage,
            Value = couponValue,
            Minimum = 50m,
            Active = true,
            UsageLimit = 10
        };

        var rates = new ShippingRates
        {
            Standard = 5m
        };

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: " save ",
            ExpectedTotal: expectedMerchandiseTotal,
            ExpectedShippingFee: 5m);

        _settings
            .Setup(x => x.GetCouponByCodeAsync(
                "SAVE",
                CancellationToken.None))
            .ReturnsAsync(coupon);

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(rates);

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        _sales
            .Setup(x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                CancellationToken.None))
            .Returns(Task.CompletedTask);

        // Act
        var result = await service.PlaceCustomerOrderAsync(
            command,
            "customer-1",
            "customer@example.com",
            CancellationToken.None);

        // Assert
        Assert.Equal((decimal)expectedFinalTotal, result.Total);
        Assert.Equal((decimal)expectedDiscount, result.Discount);
        Assert.Equal("SAVE", result.CouponCode);
        Assert.Equal(5m, result.ShippingFee);
        Assert.Equal(1, coupon.Uses);
        Assert.Equal(8, product.StockQuantity);

        _settings.Verify(
            x => x.GetCouponByCodeAsync(
                "SAVE",
                CancellationToken.None),
            Times.Once());

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.Is<Sale>(sale =>
                    sale.Total == expectedMerchandiseTotal &&
                    sale.Discount == expectedDiscount),
                CancellationToken.None),
            Times.Once());
    }

    private void SetupOrderDependencies(Coupon coupon)
    {
        var product = CreateProduct();

        var rates = new ShippingRates
        {
            Standard = 5m
        };

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(rates);

        _settings
            .Setup(x => x.GetCouponByCodeAsync(
                coupon.Code,
                CancellationToken.None))
            .ReturnsAsync(coupon);
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_InactiveCoupon_RejectsOrder()
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "SAVE20",
            Percentage = true,
            Value = 20m,
            Active = false
        };

        SetupOrderDependencies(coupon);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "SAVE20",
            ExpectedTotal: 80m,
            ExpectedShippingFee: 5m);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal("This coupon is inactive.", exception.Message);
        Assert.Equal(0, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_ExpiredCoupon_RejectsOrder()
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "EXPIRED20",
            Percentage = true,
            Value = 20m,
            Active = true,
            ExpiresUtc = DateTime.UtcNow.AddDays(-1)
        };

        SetupOrderDependencies(coupon);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "EXPIRED20",
            ExpectedTotal: 80m,
            ExpectedShippingFee: 5m);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal("This coupon has expired.", exception.Message);
        Assert.Equal(0, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_BelowMinimumPurchase_RejectsOrder()
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "MIN150",
            Percentage = true,
            Value = 20m,
            Minimum = 150m,
            Active = true
        };

        SetupOrderDependencies(coupon);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "MIN150",
            ExpectedTotal: 80m,
            ExpectedShippingFee: 5m);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Contains("requires a subtotal", exception.Message);
        Assert.Equal(0, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_UsageLimitReached_RejectsOrder()
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "LIMIT20",
            Percentage = true,
            Value = 20m,
            Active = true,
            UsageLimit = 0
        };

        SetupOrderDependencies(coupon);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "LIMIT20",
            ExpectedTotal: 80m,
            ExpectedShippingFee: 5m);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(
            "This coupon has reached its usage limit.",
            exception.Message);

        Assert.Equal(0, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }
    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    [InlineData(79)]
    [InlineData(81)]
    [InlineData(100)]
    public async Task PlaceCustomerOrderAsync_IncorrectExpectedTotal_RejectsOrder(
    int expectedTotal)
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "SAVE20",
            Percentage = true,
            Value = 20m,
            Active = true
        };

        SetupOrderDependencies(coupon);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "SAVE20",
            ExpectedTotal: expectedTotal,
            ExpectedShippingFee: 5m);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(
            "The order total changed. Apply the coupon again.",
            exception.Message);

        Assert.Equal(0, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Theory]
    [InlineData("Standard", 0)]
    [InlineData("Standard", 3)]
    [InlineData("Standard", 10)]
    [InlineData("Express", 5)]
    [InlineData("Express", 0)]
    public async Task PlaceCustomerOrderAsync_IncorrectShippingFee_RejectsOrder(
    string shippingMethod,
    int expectedFee)
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        var rates = new ShippingRates
        {
            Standard = 5m,
            Express = 12m
        };

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(rates);

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ShippingMethod: shippingMethod,
            ExpectedShippingFee: expectedFee);

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(
            "Shipping rates changed. Refresh delivery options before ordering.",
            exception.Message);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Theory]
    [InlineData(11)]
    [InlineData(15)]
    [InlineData(100)]
    public async Task PlaceCustomerOrderAsync_InsufficientStock_PreservesStock(
    int requestedQuantity)
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        var originalStock = product.StockQuantity;

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(new ShippingRates
            {
                Standard = 5m
            });

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, requestedQuantity)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ExpectedShippingFee: 5m);

        // Act
        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.PlaceCustomerOrderAsync(
                    command,
                    "customer-1",
                    "customer@example.com",
                    CancellationToken.None));

        // Assert
        Assert.Contains("Not enough stock", exception.Message);

        Assert.Equal(originalStock, product.StockQuantity);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }
    [Fact]
    public async Task PlaceCustomerOrderAsync_InvalidShippingFee_DoesNotReduceStock()
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        var originalStock = product.StockQuantity;

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(new ShippingRates
            {
                Standard = 5m
            });

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ExpectedShippingFee: 0m);

        // Act
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(originalStock, product.StockQuantity);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_InvalidShippingFee_DoesNotConsumeCoupon()
    {
        // Arrange
        var service = CreateService();

        var coupon = new Coupon
        {
            Code = "SAVE20",
            Percentage = true,
            Value = 20m,
            Active = true,
            UsageLimit = 5
        };

        SetupOrderDependencies(coupon);

        var originalUses = coupon.Uses;

        var command = new PlaceCustomerOrderCommand(
            [new SaleLineCommand(1, 2)],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            CouponCode: "SAVE20",
            ExpectedTotal: 80m,
            ExpectedShippingFee: 0m);

        // Act
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        // Assert
        Assert.Equal(originalUses, coupon.Uses);

        _sales.Verify(
            x => x.AddCustomerOrderAndSaveAsync(
                It.IsAny<Sale>(),
                It.IsAny<CancellationToken>()),
            Times.Never());
    }

    [Fact]
    public async Task PlaceCustomerOrderAsync_CombinedQuantityExceedsIntMax_RejectsOrder()
    {
        // Arrange
        var service = CreateService();

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(new ShippingRates
            {
                Standard = 5m
            });

        var command = new PlaceCustomerOrderCommand(
            [
                new SaleLineCommand(1, int.MaxValue),
            new SaleLineCommand(1, 1)
            ],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ExpectedShippingFee: 5m);

        // Act and Assert
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.PlaceCustomerOrderAsync(
                command,
                "customer-1",
                "customer@example.com",
                CancellationToken.None));

        _products.VerifyNoOtherCalls();
        _sales.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(int.MaxValue - 2)]
    [InlineData(int.MaxValue - 1)]
    public async Task PlaceCustomerOrderAsync_ValidCombinedQuantity_ReachesStockValidation(
    int firstQuantity)
    {
        // Arrange
        var service = CreateService();
        var product = CreateProduct();

        _settings
            .Setup(x => x.GetShippingRatesAsync(
                CancellationToken.None))
            .ReturnsAsync(new ShippingRates
            {
                Standard = 5m
            });

        _products
            .Setup(x => x.GetByIdAsync(
                1,
                CancellationToken.None))
            .ReturnsAsync(product);

        var command = new PlaceCustomerOrderCommand(
            [
                new SaleLineCommand(1, firstQuantity),
            new SaleLineCommand(1, 1)
            ],
            "Test Customer",
            "1 Main Street",
            "Oslo",
            "0001",
            ExpectedShippingFee: 5m);

        // Act
        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.PlaceCustomerOrderAsync(
                    command,
                    "customer-1",
                    "customer@example.com",
                    CancellationToken.None));

        // Assert
        Assert.Contains("Not enough stock", exception.Message);

        Assert.Equal(10, product.StockQuantity);

        _products.Verify(
            x => x.GetByIdAsync(
                1,
                CancellationToken.None),
            Times.Once());

        _sales.VerifyNoOtherCalls();
    }
}