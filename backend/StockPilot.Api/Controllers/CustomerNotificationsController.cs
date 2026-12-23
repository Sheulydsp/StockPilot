using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Notifications;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Application.Common;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Customer)]
[Route("api/customer/notifications")]
public sealed class CustomerNotificationsController(InventoryDbContext db, ICustomerUpdates updates) : ControllerBase
{
    private string CustomerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<CustomerNotification> Mine => db.CustomerNotifications.Where(n => n.CustomerId == CustomerId);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token, [Range(1, 1000000)] int page = 1)
    {
        const int size = 6;
        var unread = await Mine.CountAsync(n => n.ReadUtc == null, token);
        var rows = await Mine.OrderByDescending(n => n.Id).Skip((page - 1) * size).Take(size + 1)
            .Select(n => new { n.Id, n.OrderNumber, n.CreatedUtc, n.Title, n.Detail, IsRead = n.ReadUtc != null })
            .ToListAsync(token);
        return Ok(new { unread, page, hasMore = rows.Count > size, items = rows.Take(size) });
    }

    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> Read(int id, CancellationToken token)
    {
        var mine = Mine.Where(n => n.Id == id);
        var now = DateTime.UtcNow;
        var count = await mine.Where(n => n.ReadUtc == null).ExecuteUpdateAsync(
            set => set.SetProperty(n => n.ReadUtc, now), token);
        if (count > 0) await updates.NotifyAsync(CustomerId);
        else if (!await mine.AnyAsync(token)) return NotFound();
        return NoContent();
    }
}
