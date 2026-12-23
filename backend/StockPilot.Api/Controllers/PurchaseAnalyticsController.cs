using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/analytics/purchases")]
[Authorize(Roles = StockPilotRoles.Management)]
public sealed class PurchaseAnalyticsController(InventoryDbContext database) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PurchaseReport>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        CancellationToken token)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? end.AddDays(-Math.Min(29, end.DayNumber));
        if (start > end)
            return Problem(statusCode: 400, detail: "The start date must be on or before the end date.");

        var startUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var query = database.PurchaseOrders.AsNoTracking().Where(o => o.CreatedUtc >= startUtc);
        if (end < DateOnly.MaxValue)
        {
            var until = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(o => o.CreatedUtc < until);
        }

        var rows = await query.OrderByDescending(o => o.CreatedUtc).ThenByDescending(o => o.Id)
            .Select(o => new PurchaseRow(o.OrderNumber, o.CreatedUtc, o.SupplierId, o.SupplierName, o.Status,
                o.Lines.Sum(l => (long)l.OrderedQuantity), o.Lines.Sum(l => (long)l.ReceivedQuantity),
                o.Lines.Sum(l => l.UnitCost * l.OrderedQuantity), o.Lines.Sum(l => l.UnitCost * l.ReceivedQuantity)))
            .ToListAsync(token);

        // Group by stable ID even if the supplier was renamed after an earlier order.
        var suppliers = rows.GroupBy(o => o.SupplierId)
            .Select(g => new SupplierReport(g.Key, g.First().SupplierName, PurchaseTotals.For(g)))
            .OrderByDescending(s => s.Totals.OrderedValue).ThenBy(s => s.Name).ToArray();
        return Ok(new PurchaseReport(start, end, PurchaseTotals.For(rows), suppliers, rows));
    }
}

public sealed record PurchaseReport(DateOnly From, DateOnly To, PurchaseTotals Totals,
    IReadOnlyList<SupplierReport> Suppliers, IReadOnlyList<PurchaseRow> Orders);
public sealed record SupplierReport(int Id, string Name, PurchaseTotals Totals);
public sealed record PurchaseRow(string OrderNumber, DateTime CreatedUtc, int SupplierId, string SupplierName,
    string Status, long OrderedUnits, long ReceivedUnits, decimal OrderedValue, decimal ReceivedValue)
{
    public long RemainingUnits => OrderedUnits - ReceivedUnits;
    public decimal OutstandingValue => OrderedValue - ReceivedValue;
}

public sealed record PurchaseTotals(int OrderCount, int OpenOrders, long OrderedUnits, long ReceivedUnits,
    decimal OrderedValue, decimal ReceivedValue)
{
    public long RemainingUnits => OrderedUnits - ReceivedUnits;
    public decimal OutstandingValue => OrderedValue - ReceivedValue;

    public static PurchaseTotals For(IEnumerable<PurchaseRow> rows) =>
        new(rows.Count(), rows.Count(o => o.RemainingUnits > 0), rows.Sum(o => o.OrderedUnits),
            rows.Sum(o => o.ReceivedUnits), rows.Sum(o => o.OrderedValue), rows.Sum(o => o.ReceivedValue));
}
