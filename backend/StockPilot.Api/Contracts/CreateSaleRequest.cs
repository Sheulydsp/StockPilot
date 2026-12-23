using System.ComponentModel.DataAnnotations;

namespace StockPilot.Api.Contracts;

public sealed class CreateSaleRequest
{
    [Required, MinLength(1)]
    public IReadOnlyList<CreateSaleLineRequest> Items { get; init; } = [];
}

public sealed class CreateSaleLineRequest
{
    [Range(1, int.MaxValue)]
    public int ProductId { get; init; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; init; }
}
