using StockPilot.Application.Finance.DTOs;
using StockPilot.Application.Finance.Models;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Finance;
using StockPilot.Application.Finance.Interfaces;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed class ProfitReadRepository(
    InventoryDbContext db) : IProfitReadRepository
{
    public async Task<(CostLine[] Lines, ExpenseRow[] Expenses)>
        GetPeriodDataAsync(
            DateOnly start,
            DateOnly end,
            CancellationToken cancellationToken)
    {
        var first = start.ToDateTime(
            TimeOnly.MinValue, DateTimeKind.Utc);

        var until = end.AddDays(1).ToDateTime(
            TimeOnly.MinValue, DateTimeKind.Utc);

        var rows = await db.Sales
            .AsNoTracking()
            .Where(s =>
                s.CreatedUtc >= first &&
                s.CreatedUtc < until &&
                (s.CustomerOrder == null ||
                (s.CustomerOrder.Status != "Cancelled" &&
                 s.CustomerOrder.PaymentStatus != "Pending")))
            .SelectMany(s => s.Items, (s, l) => new
            {
                l.Id,
                s.CreatedUtc,
                s.OrderNumber,
                l.Sku,
                l.ProductName,
                l.Quantity,
                l.ReturnedQuantity,
                l.UnitPrice,
                l.UnitCost,

                Damaged = db.Set<RequestedLine>()
                    .Where(x =>
                        x.SaleLineId == l.Id &&
                        db.ReturnRequests.Any(r =>
                            r.Id == x.ReturnRequestId &&
                            r.Status == "Refunded"))
                    .Sum(x => x.Received - x.Resellable) ?? 0
            })
            .OrderByDescending(l => l.CreatedUtc)
            .ThenBy(l => l.Id)
            .ToArrayAsync(cancellationToken);

        var lines = rows.Select(l => new CostLine(
            l.Id,
            DateOnly.FromDateTime(l.CreatedUtc),
            l.OrderNumber,
            l.Sku,
            l.ProductName,
            l.Quantity,
            l.ReturnedQuantity,
            l.Damaged,
            l.UnitPrice,
            l.UnitCost
        )).ToArray();

        var expenses = await db.OperatingExpenses
            .AsNoTracking()
            .Where(e =>
                !e.Voided &&
                e.Date >= start &&
                e.Date <= end)
            .OrderByDescending(e => e.Date)
            .ThenByDescending(e => e.Id)
            .Select(e => new ExpenseRow(
                e.Id,
                e.Date,
                e.Description,
                e.Amount))
            .ToArrayAsync(cancellationToken);

        return (lines, expenses);
    }

    public async Task<ProductCost[]> GetProductCostsAsync(
        CancellationToken cancellationToken)
    {
        return await db.Products
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new ProductCost(
                p.Id,
                p.Sku,
                p.Name,
                p.UnitCost))
            .ToArrayAsync(cancellationToken);
    }

    public async Task<ProfitQueryData> GetOverviewDataAsync(
    DateOnly start,
    DateOnly end,
    CancellationToken cancellationToken)
    {
        var products = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new InventorySnapshot(
                p.StockQuantity,
                p.ReorderLevel,
                p.UnitCost))
            .ToArrayAsync(cancellationToken);

        var first = start.ToDateTime(
            TimeOnly.MinValue, DateTimeKind.Utc);

        var until = end.AddDays(1).ToDateTime(
            TimeOnly.MinValue, DateTimeKind.Utc);

        var statuses = await db.Sales
            .AsNoTracking()
            .Where(s => s.CreatedUtc >= first &&
                        s.CreatedUtc < until)
            .GroupBy(s =>
                s.CustomerOrder == null
                    ? "Walk-in"
                    : s.CustomerOrder.PaymentStatus == "Pending"
                        ? "Pending payment"
                        : s.CustomerOrder.Status)
            .Select(g => new
            {
                Label = g.Key,
                Count = g.Count()
            })
            .OrderBy(x => x.Label)
            .ToArrayAsync(cancellationToken);

        var activity = await db.AuditEntries
            .AsNoTracking()
            .OrderByDescending(a => a.Id)
            .Take(6)
            .Select(a => new RecentActivityDto(
                a.Id,
                a.EntityLabel,
                a.Action,
                a.OccurredUtc))
            .ToArrayAsync(cancellationToken);

        var pending = await db.ReturnRequests
            .CountAsync(
                r => r.Status == "Pending",
                cancellationToken);

        var shipping = await db.CustomerOrders
            .CountAsync(o =>
                o.PaymentStatus != "Pending" &&
                (o.Status == "Placed" ||
                 o.Status == "Processing"),
                cancellationToken);

        var incoming = await db.PurchaseOrders
            .CountAsync(o =>
                o.Status == "Ordered" ||
                o.Status == "Partially received",
                cancellationToken);

        return new ProfitQueryData(
            products,
            statuses.Select(s =>
                new OrderStatusDto(s.Label, s.Count)).ToArray(),
            activity,
            pending,
            shipping,
            incoming);
    }
}