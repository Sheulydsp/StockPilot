using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Notifications;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Management)]
[Route("api/admin/notifications")]
public sealed class NotificationsController(InventoryDbContext db) : ControllerBase
{
    private string AdminId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token, [Range(1, 1000000)] int page = 1)
    {
        const int size = 6;
        var reads = db.ReturnNotificationReads.Where(x => x.AdminId == AdminId);
        var query = db.ReturnRequests.AsNoTracking();
        var pending = await query.CountAsync(r => r.Status == "Pending", token);
        var unread = await query.CountAsync(r => !reads.Any(x => x.RequestId == r.Id), token);
        var rows = await query.OrderByDescending(r => r.Id).Skip((page - 1) * size).Take(size + 1)
            .Select(r => new
            {
                r.Id, r.Sale.OrderNumber, r.CreatedUtc, r.Status,
                Units = r.Lines.Sum(l => (long)l.Quantity),
                Amount = (from l in r.Lines
                          join item in db.Set<StockPilot.Domain.Sales.SaleLine>() on l.SaleLineId equals item.Id
                          select l.Quantity * item.UnitPrice).Sum(),
                IsRead = reads.Any(x => x.RequestId == r.Id)
            }).ToListAsync(token);
        var stock = await db.Products.Where(p => p.IsActive && p.StockQuantity <= p.ReorderLevel)
            .GroupBy(p => 1).Select(g => new { Total = g.Count(), Out = g.Count(p => p.StockQuantity == 0) })
            .SingleOrDefaultAsync(token);
        return Ok(new { stock, pending, unread, page, hasMore = rows.Count > size, items = rows.Take(size) });
    }

    [HttpPut("{id:int}/read")]
    public async Task<IActionResult> Read(int id, CancellationToken token)
    {
        if (!await db.ReturnRequests.AnyAsync(r => r.Id == id, token)) return NotFound();
        var key = new ReturnNotificationRead { AdminId = AdminId, RequestId = id };
        if (await db.ReturnNotificationReads.AnyAsync(x => x.AdminId == AdminId && x.RequestId == id, token))
            return NoContent();
        db.ReturnNotificationReads.Add(key);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        {
            if (!await db.ReturnNotificationReads.AnyAsync(x => x.AdminId == AdminId && x.RequestId == id, token))
                throw;
        }
        return NoContent();
    }
}
