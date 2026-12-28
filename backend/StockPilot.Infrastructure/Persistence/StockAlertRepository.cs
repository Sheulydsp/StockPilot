using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.Interfaces;
using StockPilot.Application.StockAlerts.Models;

namespace StockPilot.Infrastructure.Persistence;

public sealed class StockAlertRepository(
    InventoryDbContext db) : IStockAlertRepository
{
    public async Task<PagedResult<StockAlertData>> GetAlertsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? productId,
        DateTime since,
        CancellationToken cancellationToken)
    {
        var query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive &&
                        p.StockQuantity <= p.ReorderLevel);

        if (productId.HasValue)
            query = query.Where(p => p.Id == productId);

        if (status == "low")
            query = query.Where(p => p.StockQuantity > 0);

        if (status == "out")
            query = query.Where(p => p.StockQuantity == 0);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();

            query = query.Where(p =>
                p.Sku.Contains(term) ||
                p.Name.ToUpper().Contains(term));
        }

        var count = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderBy(p => p.StockQuantity)
            .ThenBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.Sku,
                p.StockQuantity,
                p.ReorderLevel,
                p.UnitCost
            })
            .ToArrayAsync(cancellationToken);

        if (rows.Length == 0)
            return new([], page, pageSize, count);

        var ids = rows.Select(r => r.Id).ToArray();

        // Retrieve net sales during the selected period.
        var demand = await db.Sales
            .Where(s => s.CreatedUtc >= since &&
                (s.CustomerOrder == null ||
                (s.CustomerOrder.Status != "Cancelled" &&
                 s.CustomerOrder.PaymentStatus != "Pending")))
            .SelectMany(s => s.Items)
            .Where(l => ids.Contains(l.ProductId))
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                Id = g.Key,
                Units = g.Sum(l =>
                    (long)l.Quantity - l.ReturnedQuantity)
            })
            .ToDictionaryAsync(
                x => x.Id,
                x => x.Units,
                cancellationToken);

        // Retrieve purchase order information.
        var purchases =
            from line in db.PurchaseOrderLines
            join order in db.PurchaseOrders
                on line.PurchaseOrderId equals order.Id
            where ids.Contains(line.ProductId)
            select new
            {
                line.ProductId,
                line.UnitCost,
                line.OrderedQuantity,
                line.ReceivedQuantity,
                order.SupplierId,
                order.Status,
                order.Id,
                order.CreatedUtc
            };

        // Calculate outstanding incoming stock.
        var incoming = await purchases
            .Where(x => x.Status == "Ordered" ||
                        x.Status == "Partially received")
            .GroupBy(x => x.ProductId)
            .Select(g => new
            {
                Id = g.Key,
                Units = g.Sum(x =>
                    (long)x.OrderedQuantity - x.ReceivedQuantity)
            })
            .ToDictionaryAsync(
                x => x.Id,
                x => x.Units,
                cancellationToken);

        // Retrieve the latest qualifying active supplier.
        var suppliers = await (
            from item in purchases
            join supplier in db.Suppliers
                on item.SupplierId equals supplier.Id
            where supplier.IsActive &&
                  item.ReceivedQuantity > 0
            select new
            {
                item.ProductId,
                item.Id,
                item.CreatedUtc,
                item.SupplierId,
                supplier.Name,
                item.UnitCost
            })
            .GroupBy(x => x.ProductId)
            .Select(g => g
                .OrderByDescending(x => x.CreatedUtc)
                .ThenByDescending(x => x.Id)
                .First())
            .ToDictionaryAsync(
                x => x.ProductId,
                cancellationToken);

        var alerts = rows.Select(p =>
        {
            var last = suppliers.GetValueOrDefault(p.Id);

            return new StockAlertData(
                p.Id,
                p.Name,
                p.Sku,
                p.StockQuantity,
                p.ReorderLevel,
                demand.GetValueOrDefault(p.Id),
                incoming.GetValueOrDefault(p.Id),
                last?.SupplierId,
                last?.Name,
                last?.UnitCost ?? p.UnitCost);
        }).ToArray();

        return new PagedResult<StockAlertData>(
            alerts, page, pageSize, count);
    }
}