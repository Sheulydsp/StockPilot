using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Common;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

public sealed record StockAlert(int Id, string Name, string Sku, int StockQuantity, int ReorderLevel,
    long Sold, long Incoming, int? SupplierId, string? Supplier, decimal? UnitCost)
{
    public decimal? DaysLeft => StockQuantity == 0 ? 0 : Sold == 0 ? null :
        decimal.Ceiling(StockQuantity * 30m / Sold * 10) / 10;
    public long Suggested => Math.Clamp(ReorderLevel + Math.Max(1L, Sold) - StockQuantity - Incoming, 0, int.MaxValue);
}

[ApiController, Authorize(Roles = StockPilotRoles.Operations)]
[Route("api/admin/stock-alerts")]
public sealed class StockAlertsController(InventoryDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<StockAlert>> List(CancellationToken token, [Range(1,1000000)] int page=1,
        [Range(1,100)] int pageSize=10, [MaxLength(100)] string? search=null,
        [RegularExpression("^(low|out)$")] string? status=null, int? productId=null)
    {
        var query = db.Products.AsNoTracking().Where(p => p.IsActive && p.StockQuantity <= p.ReorderLevel);
        if (productId.HasValue) query = query.Where(p => p.Id == productId);
        if (status == "low") query = query.Where(p => p.StockQuantity > 0);
        if (status == "out") query = query.Where(p => p.StockQuantity == 0);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(p => p.Sku.Contains(term) || p.Name.ToUpper().Contains(term));
        }
        var count = await query.CountAsync(token);
        var rows = await query.OrderBy(p => p.StockQuantity).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new { p.Id, p.Name, p.Sku, p.StockQuantity, p.ReorderLevel, p.UnitCost }).ToArrayAsync(token);
        if (rows.Length == 0) return new([], page, pageSize, count);
        var ids = rows.Select(r => r.Id).ToArray();
        var since = DateTime.UtcNow.AddDays(-30);
        var demand = await db.Sales.Where(s => s.CreatedUtc >= since &&
                (s.CustomerOrder == null || (s.CustomerOrder.Status != "Cancelled" && s.CustomerOrder.PaymentStatus != "Pending")))
            .SelectMany(s => s.Items).Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId).Select(g => new { Id = g.Key, Units = g.Sum(l => (long)l.Quantity - l.ReturnedQuantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Units, token);

        var purchases = from line in db.PurchaseOrderLines
                        join order in db.PurchaseOrders on line.PurchaseOrderId equals order.Id
                        where ids.Contains(line.ProductId)
                        select new { line.ProductId, line.UnitCost, line.OrderedQuantity, line.ReceivedQuantity,
                            order.SupplierId, order.Status, order.Id, order.CreatedUtc };
        var incoming = await purchases.Where(x => x.Status == "Ordered" || x.Status == "Partially received")
            .GroupBy(x => x.ProductId).Select(g => new { Id = g.Key, Units = g.Sum(x => (long)x.OrderedQuantity - x.ReceivedQuantity) })
            .ToDictionaryAsync(x => x.Id, x => x.Units, token);

        var suppliers = await (from item in purchases
            join supplier in db.Suppliers on item.SupplierId equals supplier.Id
            where supplier.IsActive && item.ReceivedQuantity > 0
            select new {item.ProductId, item.Id, item.CreatedUtc, item.SupplierId, supplier.Name, item.UnitCost})
            .GroupBy(x => x.ProductId)
            .Select(g => g.OrderByDescending(x => x.CreatedUtc).ThenByDescending(x => x.Id).First())
            .ToDictionaryAsync(x => x.ProductId, token);

        return new(rows.Select(p => {
            var last = suppliers.GetValueOrDefault(p.Id);
            return new StockAlert(p.Id, p.Name, p.Sku, p.StockQuantity, p.ReorderLevel,
                demand.GetValueOrDefault(p.Id), incoming.GetValueOrDefault(p.Id),
                last?.SupplierId, last?.Name, last?.UnitCost ?? p.UnitCost);
        }).ToArray(), page, pageSize, count);
    }
}
