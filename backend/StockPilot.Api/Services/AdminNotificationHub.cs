using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using StockPilot.Api.Controllers;

namespace StockPilot.Api.Services;

[Authorize(Roles = StockPilotRoles.Management)]
public sealed class AdminNotificationHub : Hub;
