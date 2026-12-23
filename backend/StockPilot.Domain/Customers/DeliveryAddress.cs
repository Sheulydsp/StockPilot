namespace StockPilot.Domain.Customers;

public sealed class DeliveryAddress
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string CustomerId { get; init; }
    public string Label { get; set; } = "";
    public string RecipientName { get; set; } = "";
    public string AddressLine { get; set; } = "";
    public string City { get; set; } = "";
    public string PostalCode { get; set; } = "";
}
