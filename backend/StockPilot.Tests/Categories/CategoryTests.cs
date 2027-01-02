using StockPilot.Domain.Products;

namespace StockPilot.Tests.Categories;

public sealed class CategoryTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void Constructor_BlankName_ThrowsArgumentException(
        string name)
    {
        Assert.Throws<ArgumentException>(
            () => new Category(name));
    }

    [Fact]
    public void Rename_Over80Characters_RejectsChangeAndPreservesName()
    {
        // Arrange
        var category = new Category("Tea");
        var invalidName = new string('a', 81);

        // Act
        Assert.Throws<ArgumentException>(
            () => category.Rename(invalidName));

        // Assert
        Assert.Equal("Tea", category.Name);
        Assert.Equal("TEA", category.NormalizedName);
    }

    [Fact]
    public void Rename_Exactly80Characters_AcceptsName()
    {
        var category = new Category("Tea");
        var name = new string('a', 80);

        category.Rename(name);

        Assert.Equal(name, category.Name);
        Assert.Equal(
            new string('A', 80),
            category.NormalizedName);
    }

    [Fact]
    public void Constructor_TrimsAndNormalizesName()
    {
        var category = new Category("  Green Tea  ");

        Assert.Equal("Green Tea", category.Name);
        Assert.Equal("GREEN TEA", category.NormalizedName);
    }
}