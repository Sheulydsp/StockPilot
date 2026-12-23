namespace StockPilot.Domain.Products;

public sealed class Product
{
    private Product() { }

    public Product(string sku, string name, decimal unitPrice, int initialStock, int reorderLevel, string? description = null)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new ArgumentException("SKU is required.", nameof(sku));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Product name is required.", nameof(name));
        if (unitPrice < 0.01m) throw new ArgumentOutOfRangeException(nameof(unitPrice), "Price must be at least 0.01.");
        if (initialStock < 0) throw new ArgumentOutOfRangeException(nameof(initialStock), "Initial stock cannot be negative.");
        if (reorderLevel < 0) throw new ArgumentOutOfRangeException(nameof(reorderLevel), "Reorder level cannot be negative.");

        Sku = sku.Trim().ToUpperInvariant();
        Name = name.Trim();
        Description = description?.Trim();
        UnitPrice = unitPrice;
        StockQuantity = initialStock;
        ReorderLevel = reorderLevel;
        CreatedUtc = DateTime.UtcNow;
        IsActive = true;
    }

    public int Id { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal UnitPrice { get; private set; }
    public int? CategoryId { get; private set; }
    public Category? Category { get; private set; }
    public Guid? PhotoVersion { get; private set; }
    public void SetCatalog(Category? category, Guid? photoVersion)
    {
        Category = category;
        CategoryId = category?.Id;
        PhotoVersion = photoVersion;
    }

    public decimal? UnitCost { get; private set; }
    public void SetUnitCost(decimal cost)
    {
        if (cost < 0 || decimal.Round(cost, 2) != cost)
            throw new ArgumentOutOfRangeException(nameof(cost));
        UnitCost = cost;
        StockVersion++;
        UpdatedUtc = DateTime.UtcNow;
    }

    public int StockQuantity { get; private set; }
    public int StockVersion { get; private set; }
    public int ReorderLevel { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedUtc { get; private set; }
    public DateTime UpdatedUtc { get; private set; }

    public bool IsLowStock => StockQuantity <= ReorderLevel;

    public void AdjustStock(int quantityChange)
    {
        if (quantityChange == 0) throw new ArgumentOutOfRangeException(nameof(quantityChange), "Stock change cannot be zero.");

        var updatedQuantity = StockQuantity + quantityChange;
        if (updatedQuantity < 0) throw new InvalidOperationException("Stock cannot fall below zero.");

        StockQuantity = updatedQuantity;
        StockVersion++;
        UpdatedUtc = DateTime.UtcNow;
    }

    public void UpdateDetails(string sku, string name, string? description, decimal unitPrice, int reorderLevel)
    {
        if (string.IsNullOrWhiteSpace(sku)) throw new ArgumentException("SKU is required.", nameof(sku));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Product name is required.", nameof(name));
        if (unitPrice < 0.01m) throw new ArgumentOutOfRangeException(nameof(unitPrice), "Price must be at least 0.01.");
        if (reorderLevel < 0) throw new ArgumentOutOfRangeException(nameof(reorderLevel), "Reorder level cannot be negative.");

        Sku = sku.Trim().ToUpperInvariant();
        Name = name.Trim();
        Description = description?.Trim();
        UnitPrice = unitPrice;
        ReorderLevel = reorderLevel;
        StockVersion++;
        UpdatedUtc = DateTime.UtcNow;
    }

    public void SetActive(bool isActive)
    {
        if (IsActive == isActive) return;
        IsActive = isActive;
        StockVersion++;
        UpdatedUtc = DateTime.UtcNow;
    }
}
