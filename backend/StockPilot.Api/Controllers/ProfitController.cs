using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Finance;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Finance;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Management)]
[Route("api/analytics/profit")]
public sealed class ProfitController(InventoryDbContext db) : ControllerBase
{
    public sealed record CostInput([Required] decimal? UnitCost, decimal? PreviousCost);
    public sealed record ExpenseInput([Required] DateOnly? Date, [Required, MaxLength(160)] string Description, decimal Amount);
    private string Email => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "";
    private static bool Valid(decimal amount) => amount >= 0 && amount <= 9999999999999999.99m && decimal.Round(amount, 2) == amount;

    [HttpGet]
    public async Task<ActionResult<ProfitReport>> Get([FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to, CancellationToken token)
    {
        var start = from!.Value;
        var end = to!.Value;
        if (start > end || end.DayNumber - start.DayNumber > 3660 || end == DateOnly.MaxValue)
            return Problem(statusCode: 400, detail: "Choose a valid reporting period of up to ten years.");
        var (lines, expenses) = await LoadPeriod(start, end, token);
        var products = await db.Products.AsNoTracking().OrderBy(p => p.Name)
            .Select(p => new ProductCost(p.Id, p.Sku, p.Name, p.UnitCost)).ToArrayAsync(token);
        return Ok(ProfitReport.Build(start, end, lines, expenses, products));
    }

    private async Task<(CostLine[], ExpenseRow[])> LoadPeriod(DateOnly start, DateOnly end, CancellationToken token)
    {
        var first = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var until = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        // Attribute returns to the original sale, as in the Sales report.
        var rows = await db.Sales.AsNoTracking()
            .Where(s => s.CreatedUtc >= first && s.CreatedUtc < until &&
                (s.CustomerOrder == null || s.CustomerOrder.Status != "Cancelled" && s.CustomerOrder.PaymentStatus != "Pending"))
            .SelectMany(s => s.Items, (s, l) => new
            {
                l.Id, s.CreatedUtc, s.OrderNumber, l.Sku, l.ProductName, l.Quantity,
                l.ReturnedQuantity, l.UnitPrice, l.UnitCost,
                Damaged = db.Set<RequestedLine>().Where(x => x.SaleLineId == l.Id &&
                    db.ReturnRequests.Any(r => r.Id == x.ReturnRequestId && r.Status == "Refunded"))
                    .Sum(x => x.Received - x.Resellable) ?? 0
            }).OrderByDescending(l => l.CreatedUtc).ThenBy(l => l.Id).ToArrayAsync(token);
        var lines = rows.Select(l => new CostLine(l.Id, DateOnly.FromDateTime(l.CreatedUtc), l.OrderNumber,
            l.Sku, l.ProductName, l.Quantity, l.ReturnedQuantity, l.Damaged, l.UnitPrice, l.UnitCost)).ToArray();
        var expenses = await db.OperatingExpenses.AsNoTracking()
            .Where(e => !e.Voided && e.Date >= start && e.Date <= end)
            .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
            .Select(e => new ExpenseRow(e.Id, e.Date, e.Description, e.Amount)).ToArrayAsync(token);
        return (lines, expenses);
    }

    [HttpGet("/api/analytics/overview")]
    public async Task<IActionResult> Overview([FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to, CancellationToken token)
    {
        var start = from!.Value;
        var end = to!.Value;
        var days = end.DayNumber - start.DayNumber + 1;
        if (days is < 1 or > 3660 || start.DayNumber < days || end == DateOnly.MaxValue)
            return Problem(statusCode: 400, detail: "Choose a valid period of up to ten years.");
        var (all, expenses) = await LoadPeriod(start.AddDays(-days), end, token);
        var current = all.Where(l => l.Date >= start).ToArray();
        var previous = all.Where(l => l.Date < start).ToArray();
        static int CountOrders(CostLine[] lines) => lines.Select(l => l.OrderNumber).Distinct().Count();

        var products = await db.Products.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.StockQuantity, p.ReorderLevel, p.UnitCost }).ToListAsync(token);
        var first = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var until = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var statuses = await db.Sales.Where(s => s.CreatedUtc >= first && s.CreatedUtc < until)
            .GroupBy(s => s.CustomerOrder == null ? "Walk-in" : s.CustomerOrder.PaymentStatus == "Pending" ? "Pending payment" : s.CustomerOrder.Status)
            .Select(g => new { Label = g.Key, Count = g.Count() }).OrderBy(x => x.Label).ToArrayAsync(token);
        var activity = await db.AuditEntries.OrderByDescending(a => a.Id).Take(6)
            .Select(a => new { a.Id, a.EntityLabel, a.Action, a.OccurredUtc }).ToArrayAsync(token);

        // Keep the chart readable for both short and multi-year ranges.
        var width = (days + 11) / 12;
        int Bucket(DateOnly date) => (date.DayNumber - start.DayNumber) / width;
        var linesByBucket = current.ToLookup(l => Bucket(l.Date));
        var expensesByBucket = expenses.Where(e => e.Date >= start).ToLookup(e => Bucket(e.Date));
        var trend = Enumerable.Range(0, Bucket(end) + 1).Select(i => new {
            From = start.AddDays(i * width), To = start.AddDays(Math.Min(days, (i + 1) * width) - 1),
            Totals = ProfitTotals.Calculate(linesByBucket[i].ToArray(), expensesByBucket[i])
        });
        return Ok(new {
            Totals = ProfitTotals.Calculate(current, expenses.Where(e => e.Date >= start)),
            Previous = ProfitTotals.Calculate(previous, expenses.Where(e => e.Date < start)),
            Orders = CountOrders(current), PreviousOrders = CountOrders(previous),
            Trend = trend, Statuses = statuses, Activity = activity,
            Best = current.Where(l => l.NetUnits > 0).GroupBy(l => l.Sku)
                .Select(g => new { g.First().Name, Sku = g.Key, Units = g.Sum(l => l.NetUnits) })
                .OrderByDescending(x => x.Units).ThenBy(x => x.Name).Take(5),
            Inventory = products.Any(p => p.StockQuantity > 0 && p.UnitCost == null)
                ? (decimal?)null : products.Sum(p => p.StockQuantity * p.UnitCost.GetValueOrDefault()),
            Missing = products.Count(p => p.UnitCost == null),
            OutOfStock = products.Count(p => p.StockQuantity == 0),
            Low = products.Count(p => p.StockQuantity > 0 && p.StockQuantity <= p.ReorderLevel),
            Healthy = products.Count(p => p.StockQuantity > p.ReorderLevel),
            Pending = await db.ReturnRequests.CountAsync(r => r.Status == "Pending", token),
            Shipping = await db.CustomerOrders.CountAsync(o => o.PaymentStatus != "Pending" && (o.Status == "Placed" || o.Status == "Processing"), token),
            Incoming = await db.PurchaseOrders.CountAsync(o => o.Status == "Ordered" || o.Status == "Partially received", token)
        });
    }

    [HttpPut("costs/{scope}/{id:int}")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> SetCost(string scope, int id, CostInput input, CancellationToken token)
    {
        var cost = input.UnitCost!.Value;
        if (!Valid(cost)) return Problem(statusCode: 400, detail: "Enter a non-negative cost with up to two decimal places.");
        string label;
        if (scope == "products")
        {
            var product = await db.Products.FindAsync([id], token);
            if (product == null) return NotFound();
            if (input.PreviousCost != product.UnitCost) return Stale();
            product.SetUnitCost(cost);
            label = product.Sku;
        }
        else if (scope == "lines")
        {
            var line = await db.Set<SaleLine>().FindAsync([id], token);
            if (line == null) return NotFound();
            if (input.PreviousCost != line.UnitCost) return Stale();
            line.CorrectUnitCost(cost);
            label = line.Sku;
        }
        else return NotFound();
        return await Commit(scope == "products" ? "Product" : "Sale line", id, label, "Unit cost changed",
            input.PreviousCost?.ToString("F2") ?? "Unknown", cost.ToString("F2"), token);
    }

    [HttpPost("expenses")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> AddExpense(ExpenseInput input, CancellationToken token)
    {
        if (!Valid(input.Amount) || input.Amount <= 0)
            return Problem(statusCode: 400, detail: "Enter a positive expense with up to two decimal places.");
        var expense = new OperatingExpense(input.Date!.Value, input.Description, input.Amount, Email);
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        db.OperatingExpenses.Add(expense);
        await db.SaveChangesAsync(token);
        var result = await Commit("Expense", expense.Id, expense.Description, "Expense added", "None", $"{expense.Date:yyyy-MM-dd} USD {expense.Amount:F2}", token);
        await transaction.CommitAsync(token);
        return result;
    }

    [HttpPost("expenses/{id:int}/void")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> Void(int id, CancellationToken token)
    {
        var expense = await db.OperatingExpenses.FindAsync([id], token);
        if (expense == null) return NotFound();
        if (expense.Voided) return NoContent();
        expense.Void();
        return await Commit("Expense", id, expense.Description, "Expense voided", $"{expense.Amount:F2}", "Void", token);
    }

    private ObjectResult Stale() => Problem(statusCode: 409, detail: "The record changed. Refresh and try again.");

    private async Task<IActionResult> Commit(string type, int id, string label, string action, string before,
        string after, CancellationToken token)
    {
        db.AuditEntries.Add(new AuditEntry(type, id, label, User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            Email, action, before, after));
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return Stale(); }
        return NoContent();
    }
}
