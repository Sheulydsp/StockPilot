using StockPilot.Application.Finance.DTOs;
using StockPilot.Application.Finance.Interfaces;

namespace StockPilot.Application.Finance.Queries;

public sealed class ProfitQueryService(
    IProfitReadRepository repository) : IProfitQueryService
{
    public async Task<ProfitReport> GetProfitReportAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        if (from > to ||
            to.DayNumber - from.DayNumber > 3660 ||
            to == DateOnly.MaxValue)
        {
            throw new ArgumentException(
                "Choose a valid reporting period of up to ten years.");
        }

        var (lines, expenses) =
            await repository.GetPeriodDataAsync(
                from,
                to,
                cancellationToken);

        var products = await repository.GetProductCostsAsync(
            cancellationToken);

        return ProfitReport.Build(
            from,
            to,
            lines,
            expenses,
            products);
    }

    public async Task<ProfitOverviewDto> GetOverviewAsync(
    DateOnly from,
    DateOnly to,
    CancellationToken cancellationToken)
    {
        var days = to.DayNumber - from.DayNumber + 1;

        if (days is < 1 or > 3660 ||
            from.DayNumber < days ||
            to == DateOnly.MaxValue)
        {
            throw new ArgumentException(
                "Choose a valid period of up to ten years.");
        }

        // Retrieve current and previous period data
        var (all, expenses) =
            await repository.GetPeriodDataAsync(
                from.AddDays(-days),
                to,
                cancellationToken);

        var overview = await repository.GetOverviewDataAsync(
            from,
            to,
            cancellationToken);

        var current = all
            .Where(l => l.Date >= from)
            .ToArray();

        var previous = all
            .Where(l => l.Date < from)
            .ToArray();

        // Calculate financial totals
        var currentTotals = ProfitTotals.Calculate(
            current,
            expenses.Where(e => e.Date >= from));

        var previousTotals = ProfitTotals.Calculate(
            previous,
            expenses.Where(e => e.Date < from));

        // Count unique orders
        var orders = current
            .Select(l => l.OrderNumber)
            .Distinct()
            .Count();

        var previousOrders = previous
            .Select(l => l.OrderNumber)
            .Distinct()
            .Count();

        // Generate dashboard chart data
        var width = (days + 11) / 12;

        int Bucket(DateOnly date) =>
            (date.DayNumber - from.DayNumber) / width;

        var linesByBucket = current
            .ToLookup(l => Bucket(l.Date));

        var expensesByBucket = expenses
            .Where(e => e.Date >= from)
            .ToLookup(e => Bucket(e.Date));

        var trend = Enumerable
            .Range(0, Bucket(to) + 1)
            .Select(i => new ProfitTrendDto(
                from.AddDays(i * width),
                from.AddDays(
                    Math.Min(days, (i + 1) * width) - 1),
                ProfitTotals.Calculate(
                    linesByBucket[i].ToArray(),
                    expensesByBucket[i])))
            .ToArray();

        // Identify the five best-selling products
        var best = current
            .Where(l => l.NetUnits > 0)
            .GroupBy(l => l.Sku)
            .Select(g => new BestSellingProductDto(
                g.First().Name,
                g.Key,
                g.Sum(l => l.NetUnits)))
            .OrderByDescending(x => x.Units)
            .ThenBy(x => x.Name)
            .Take(5)
            .ToArray();

        // Calculate inventory valuation
        var products = overview.Products;

        decimal? inventory = products.Any(p =>
            p.StockQuantity > 0 && p.UnitCost == null)
            ? null
            : products.Sum(p =>
                p.StockQuantity *
                p.UnitCost.GetValueOrDefault());

        return new ProfitOverviewDto(
            Totals: currentTotals,
            Previous: previousTotals,
            Orders: orders,
            PreviousOrders: previousOrders,
            Trend: trend,
            Statuses: overview.Statuses,
            Activity: overview.Activity,
            Best: best,
            Inventory: inventory,
            Missing: products.Count(p => p.UnitCost == null),
            OutOfStock: products.Count(p => p.StockQuantity == 0),
            Low: products.Count(p =>
                p.StockQuantity > 0 &&
                p.StockQuantity <= p.ReorderLevel),
            Healthy: products.Count(p =>
                p.StockQuantity > p.ReorderLevel),
            Pending: overview.Pending,
            Shipping: overview.Shipping,
            Incoming: overview.Incoming);
    }
}