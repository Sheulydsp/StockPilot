using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.DTOs;

namespace StockPilot.Application.StockAlerts.Interfaces;

public interface IStockAlertService
{
    Task<PagedResult<StockAlertDto>> GetAlertsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? productId,
        CancellationToken cancellationToken);
}