using StockPilot.Application.Finance.DTOs;

namespace StockPilot.Application.Finance.Queries;

public interface IProfitQueryService
{
    Task<ProfitReport> GetProfitReportAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken);

    Task<ProfitOverviewDto> GetOverviewAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken);
}