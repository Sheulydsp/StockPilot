using System.ComponentModel.DataAnnotations;

namespace StockPilot.Api.Contracts;

public sealed class CreateProductRequest : IValidatableObject
{
    [Required, StringLength(32, MinimumLength = 2)]
    public string Sku { get; init; } = string.Empty;

    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; init; }

    public CatalogInput? Catalog { get; init; }
    public decimal UnitPrice { get; init; }

    [Range(0, int.MaxValue)]
    public int InitialStock { get; init; }

    [Range(0, int.MaxValue)]
    public int ReorderLevel { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UnitPrice < 0.01m || UnitPrice > 9999999999999999.99m)
        {
            yield return new ValidationResult(
                "Unit price must be between 0.01 and 9999999999999999.99.",
                [nameof(UnitPrice)]);
        }
    }
}

public sealed class AdjustStockRequest
{
    [Range(-1000000, 1000000)]
    public int QuantityChange { get; init; }
}

public sealed class UpdateProductRequest : IValidatableObject
{
    [Required, StringLength(32, MinimumLength = 2)] public string Sku { get; init; } = string.Empty;
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; init; } = string.Empty;
    [StringLength(500)] public string? Description { get; init; }
    public CatalogInput? Catalog { get; init; }
    public decimal UnitPrice { get; init; }
    [Range(0, int.MaxValue)] public int ReorderLevel { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (UnitPrice < 0.01m || UnitPrice > 9999999999999999.99m)
            yield return new ValidationResult("Unit price must be between 0.01 and 9999999999999999.99.", [nameof(UnitPrice)]);
    }
}

public sealed class SetProductActiveRequest
{
    public bool IsActive { get; init; }
}
