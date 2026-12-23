using System.ComponentModel.DataAnnotations;

namespace StockPilot.Api.Contracts;

public sealed class PlaceCustomerOrderRequest
{
    public string ShippingMethod { get; init; } = "Standard";
    public decimal ExpectedShippingFee { get; init; }
    [MaxLength(32)] public string? CouponCode { get; init; }
    public decimal? ExpectedTotal { get; init; }

    [Required, MinLength(1)]
    public IReadOnlyList<CreateSaleLineRequest> Items { get; init; } = [];

    [Required, StringLength(120, MinimumLength = 2)]
    public string RecipientName { get; init; } = string.Empty;

    [Required, StringLength(240, MinimumLength = 4)]
    public string AddressLine { get; init; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 2)]
    public string City { get; init; } = string.Empty;

    [Required, StringLength(20, MinimumLength = 2)]
    public string PostalCode { get; init; } = string.Empty;
}
