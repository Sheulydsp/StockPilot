using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using StockPilot.Api.Controllers;
using StockPilot.Application.Common;

namespace StockPilot.Api.Services;

[Authorize(Roles = StockPilotRoles.Customer)]
public sealed class CustomerNotificationHub : Hub;

public sealed class CustomerUpdates(IHubContext<CustomerNotificationHub> hub,
    ILogger<CustomerUpdates> logger) : ICustomerUpdates
{
    public async Task NotifyAsync(string customerId)
    {
        // The update is already committed. Only tell this customer's sessions to refresh.
        try { await hub.Clients.User(customerId).SendAsync("NotificationsChanged"); }
        catch (Exception ex) { logger.LogWarning(ex, "Customer notification delivery delayed."); }
    }
}
