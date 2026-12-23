namespace StockPilot.Application.Finance;

public sealed record CostLine(int Id, DateOnly Date, string OrderNumber, string Sku, string Name,
    int Quantity, int Returned, int Damaged, decimal UnitPrice, decimal? UnitCost)
{
    public int NetUnits => Quantity - Returned;
    public bool MissingCost => UnitCost is null && (NetUnits > 0 || Damaged > 0);
}

public sealed record ExpenseRow(int Id, DateOnly Date, string Description, decimal Amount);
public sealed record ProductCost(int Id, string Sku, string Name, decimal? UnitCost);
public sealed record ProfitTotals(decimal Sales, decimal Refunds, decimal? Cogs, decimal? DamageLoss,
    decimal Expenses, int MissingCosts)
{
    public decimal Revenue => Sales - Refunds;
    public decimal? GrossProfit => Revenue - Cogs;
    public decimal? NetProfit => GrossProfit - DamageLoss - Expenses;
    public decimal? GrossMargin => Margin(GrossProfit);
    public decimal? NetMargin => Margin(NetProfit);
    private decimal? Margin(decimal? value) => Revenue > 0 && value.HasValue
        ? decimal.Round(value.Value / Revenue * 100, 2, MidpointRounding.AwayFromZero) : null;

    public static ProfitTotals Calculate(IReadOnlyList<CostLine> lines, IEnumerable<ExpenseRow> expenses)
    {
        decimal? Cost(Func<CostLine, int> units) => lines.Any(l => units(l) > 0 && l.UnitCost == null)
            ? null : lines.Sum(l => units(l) * l.UnitCost.GetValueOrDefault());
        return new(lines.Sum(l => l.Quantity * l.UnitPrice), lines.Sum(l => l.Returned * l.UnitPrice),
            Cost(l => l.NetUnits), Cost(l => l.Damaged), expenses.Sum(e => e.Amount), lines.Count(l => l.MissingCost));
    }
}

public sealed record ProfitMonth(string Month, ProfitTotals Totals);
public sealed record ProfitReport(DateOnly From, DateOnly To, ProfitTotals Totals, List<ProfitMonth> Months,
    CostLine[] Lines, ExpenseRow[] Expenses, ProductCost[] Products)
{
    public static ProfitReport Build(DateOnly from, DateOnly to, CostLine[] lines, ExpenseRow[] expenses, ProductCost[] products)
    {
        var salesByMonth = lines.ToLookup(l => (l.Date.Year, l.Date.Month));
        var costsByMonth = expenses.ToLookup(e => (e.Date.Year, e.Date.Month));
        var months = new List<ProfitMonth>();
        var month = new DateOnly(from.Year, from.Month, 1);
        while (true)
        {
            var key = (month.Year, month.Month);
            months.Add(new(month.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                ProfitTotals.Calculate(salesByMonth[key].ToArray(), costsByMonth[key])));
            if (key == (to.Year, to.Month)) break;
            month = month.AddMonths(1);
        }
        return new(from, to, ProfitTotals.Calculate(lines, expenses), months, lines, expenses, products);
    }
}
