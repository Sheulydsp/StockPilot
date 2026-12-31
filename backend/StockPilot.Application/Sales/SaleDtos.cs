using StockPilot.Domain.Sales;
namespace StockPilot.Application.Sales;

public sealed record SaleLineCommand(
    int ProductId,
    int Quantity);
public sealed record CreateSaleCommand(
    IReadOnlyList<SaleLineCommand> Items);
public sealed record SaleLineDto(
    string Sku,
    string ProductName,
    int Quantity,
    decimal UnitPrice,
    decimal LineTotal,
    int Id = 0,
    int Available = 0);
public sealed record SaleReceiptDto(
    int Id,
    string OrderNumber,
    DateTime CreatedUtc,
    decimal Total,
    IReadOnlyList<SaleLineDto> Items);
public sealed record PlaceCustomerOrderCommand(
    IReadOnlyList<SaleLineCommand> Items,
    string RecipientName,
    string AddressLine,
    string City,
    string PostalCode,
    bool StripeTest = false,
    string? CouponCode = null,
    decimal? ExpectedTotal = null,
    string ShippingMethod = "Standard",
    decimal ExpectedShippingFee = 0);
public sealed record CustomerOrderDto(
    int Id,
    string OrderNumber,
    DateTime CreatedUtc,
    string Status,
    string CustomerEmail,
    decimal Total,
    string RecipientName,
    string AddressLine,
    string City,
    string PostalCode,
    IReadOnlyList<SaleLineDto> Items,
    int ReturnVersion,
    IReadOnlyList<RequestDto> Requests,
    IReadOnlyList<int> CreditNoteIds,
    string? PaymentStatus = null,
    DateTime? PaidUtc = null,
    RefundRow[]? Refunds = null,
    string? CouponCode = null,
    decimal Discount = 0,
    string? ShippingMethod = null,
    decimal ShippingFee = 0,
    string? Courier = null,
    string? TrackingNumber = null);
public sealed record RefundRow(
    decimal Amount,
    string State,
    DateTime CreatedUtc);
