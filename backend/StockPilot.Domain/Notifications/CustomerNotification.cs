namespace StockPilot.Domain.Notifications;

public sealed class CustomerNotification
{
    private CustomerNotification() { }

    public CustomerNotification(string customerId, string orderNumber, string title, string detail)
    {
        CustomerId = customerId;
        OrderNumber = orderNumber;
        Title = title;
        Detail = detail;
        CreatedUtc = DateTime.UtcNow;
    }

    public int Id { get; private set; }
    public string CustomerId { get; private set; } = "";
    public string OrderNumber { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Detail { get; private set; } = "";
    public DateTime CreatedUtc { get; private set; }
    public DateTime? ReadUtc { get; private set; }
}
