using Moq;
using StockPilot.Application.Coupons;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Products;
using StockPilot.Domain.Sales;

namespace StockPilot.Tests.Coupons;

public class CouponServiceTests
{
    private readonly Mock<ICouponRepository> coupons = new(MockBehavior.Strict);
    private readonly Mock<IOrderSettingsRepository> settings = new(MockBehavior.Strict);
    private readonly Mock<ISaleProductLookup> products = new(MockBehavior.Strict);

    private CouponService Service() => new(coupons.Object, settings.Object, products.Object);

    [Fact]
    public async Task Create_NormalizesCodeAndReturnsSavedDetails()
    {
        coupons.Setup(x => x.TryCreateAsync(It.Is<Coupon>(c => c.Code == "SAVE20"), default))
            .ReturnsAsync(true);
        var result = await Service().TryCreateAsync(new("save20", true, 20m, 10m, null, 1), default);
        Assert.Equal(new CouponDto("SAVE20", true, 20m, 10m, null, 1, 0, true), result);
    }

    [Fact]
    public async Task Create_DuplicateReturnsNull()
    {
        coupons.Setup(x => x.TryCreateAsync(It.IsAny<Coupon>(), default)).ReturnsAsync(false);
        Assert.Null(await Service().TryCreateAsync(new("DEAL", false, 5m, 0m, null, null), default));
    }

    [Fact]
    public async Task Create_InvalidPercentageDoesNotWrite()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service().TryCreateAsync(new("BAD", true, 100m, 0m, null, null), default));
        coupons.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Preview_UnknownCodeDoesNotLoadProducts()
    {
        settings.Setup(x => x.GetCouponByCodeAsync("BAD", default)).ReturnsAsync((Coupon?)null);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service().PreviewAsync(new("bad", [new(1, 1)]), default));
        products.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Preview_DuplicateLinesPreserveStockAndCouponUses()
    {
        var coupon = new Coupon { Code = "SAVE20", Percentage = true, Value = 20m };
        var product = new Product("COF-001", "Coffee", 10m, 5, 1);
        typeof(Product).GetProperty(nameof(Product.Id))!.SetValue(product, 1);
        settings.Setup(x => x.GetCouponByCodeAsync("SAVE20", default)).ReturnsAsync(coupon);
        products.Setup(x => x.GetByIdsAsync(It.Is<IReadOnlyCollection<int>>(
            ids => ids.Count == 1 && ids.Contains(1)), default))
            .ReturnsAsync(new Dictionary<int, Product> { [1] = product });

        var preview = await Service().PreviewAsync(new(" save20 ", [new(1, 1), new(1, 2)]), default);

        Assert.Equal(new CouponPreviewDto("SAVE20", 6m, 24m), preview);
        Assert.Equal(5, product.StockQuantity);
        Assert.Equal(0, coupon.Uses);
        coupons.VerifyNoOtherCalls();
    }
}
