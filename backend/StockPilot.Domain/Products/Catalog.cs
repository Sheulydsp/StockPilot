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
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var trimmed = name.Trim();

        if (trimmed.Length > 80)
        {
            throw new ArgumentException(
                "Category name cannot exceed 80 characters.",
                nameof(name));
        }

        Name = trimmed;
        NormalizedName = Name.ToUpperInvariant();
    }
}

public sealed class ProductPhoto
{
    public int ProductId { get; set; }

    public Product Product { get; set; } = null!;

    public byte[] Content { get; set; } = [];
}