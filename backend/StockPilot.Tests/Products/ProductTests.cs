using StockPilot.Domain.Products;

namespace StockPilot.Tests.Products;

public sealed class ProductTests
{
    [Fact]
    public void Constructor_NormalizesSkuAndCreatesActiveProduct()
    {
        var product = new Product(" cof-001 ", " House Blend ", 12.50m, 8, 2);

        Assert.Equal("COF-001", product.Sku);
        Assert.Equal("House Blend", product.Name);
        Assert.True(product.IsActive);
        Assert.False(product.IsLowStock);
    }

    [Fact]
    public void AdjustStock_UpdatesQuantityAndLowStockStatus()
    {
        var product = new Product("COF-001", "House Blend", 12.50m, 6, 5);

        product.AdjustStock(-1);

        Assert.Equal(5, product.StockQuantity);
        Assert.True(product.IsLowStock);
    }

    [Fact]
    public void AdjustStock_RejectsQuantityThatWouldMakeStockNegative()
    {
        var product = new Product("COF-001", "House Blend", 12.50m, 2, 1);

        Assert.Throws<InvalidOperationException>(() => product.AdjustStock(-3));
        Assert.Equal(2, product.StockQuantity);
    }

    [Fact]
    public void AdjustStock_RejectsZeroChange()
    {
        var product = new Product("COF-001", "House Blend", 12.50m, 2, 1);

        Assert.Throws<ArgumentOutOfRangeException>(() => product.AdjustStock(0));
    }

    [Theory]
    [InlineData("", "Coffee", 1, 0, 0)]
    [InlineData("SKU-1", "", 1, 0, 0)]
    [InlineData("SKU-1", "Coffee", -1, 0, 0)]
    [InlineData("SKU-1", "Coffee", 1, -1, 0)]
    [InlineData("SKU-1", "Coffee", 1, 0, -1)]
    public void Constructor_RejectsInvalidProductValues(string sku, string name, decimal price, int stock, int reorderLevel)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Product(sku, name, price, stock, reorderLevel));
    }
}
