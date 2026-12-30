using StockPilot.Application.Finance.Models;

namespace StockPilot.Application.Finance.Interfaces;

public interface IProfitReadRepository
{
    Task<(CostLine[] Lines, ExpenseRow[] Expenses)>
        GetPeriodDataAsync(
            DateOnly start,
            DateOnly end,
            CancellationToken cancellationToken);

    Task<ProductCost[]> GetProductCostsAsync(
        CancellationToken cancellationToken);

    Task<ProfitQueryData> GetOverviewDataAsync(
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken);
}