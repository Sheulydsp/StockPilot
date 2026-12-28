using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.Models;

namespace StockPilot.Application.StockAlerts.Interfaces;

public interface IStockAlertRepository
{
    Task<PagedResult<StockAlertData>> GetAlertsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? productId,
        DateTime since,
        CancellationToken cancellationToken);
}