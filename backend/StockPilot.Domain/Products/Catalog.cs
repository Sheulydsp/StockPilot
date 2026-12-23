namespace StockPilot.Domain.Products;

public sealed class Category
{
    private Category() { }
    public Category(string name) => Rename(name);
    public int Id { get; private set; }
    public string Name { get; private set; } = "";
    public string NormalizedName { get; private set; } = "";
    public void Rename(string name)
    {
        Name = name.Trim();
        NormalizedName = Name.ToUpperInvariant();
    }
}

public sealed class ProductPhoto
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public byte[] Content { get; set; } = [];
}
