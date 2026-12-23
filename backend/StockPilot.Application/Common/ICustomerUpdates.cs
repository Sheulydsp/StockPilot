namespace StockPilot.Application.Common;

public interface ICustomerUpdates
{
    Task NotifyAsync(string customerId);
}
