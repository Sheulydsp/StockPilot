using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.DTOs;
using StockPilot.Application.StockAlerts.Interfaces;
using StockPilot.Application.StockAlerts.Models;

namespace StockPilot.Application.StockAlerts.Services;

public sealed class StockAlertService(
    IStockAlertRepository repository) : IStockAlertService
{
    private const int SalesPeriodDays = 30;

    public async Task<PagedResult<StockAlertDto>> GetAlertsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? productId,
        CancellationToken cancellationToken)
    {
        var since = DateTime.UtcNow.AddDays(-SalesPeriodDays);

        var result = await repository.GetAlertsAsync(
            page,
            pageSize,
            search,
            status,
            productId,
            since,
            cancellationToken);

        var alerts = result.Items
            .Select(ToDto)
            .ToArray();

        return new PagedResult<StockAlertDto>(
            alerts,
            result.Page,
            result.PageSize,
            result.TotalCount);
    }

    private static StockAlertDto ToDto(StockAlertData data)
    {
        return new StockAlertDto(
            data.Id,
            data.Name,
            data.Sku,
            data.StockQuantity,
            data.ReorderLevel,
            data.Sold,
            data.Incoming,
            data.SupplierId,
            data.Supplier,
            data.UnitCost,
            CalculateDaysLeft(data.StockQuantity, data.Sold),
            CalculateSuggestedQuantity(data));
    }

    private static decimal? CalculateDaysLeft(
        int stockQuantity,
        long sold)
    {
        if (stockQuantity == 0)
            return 0;

        if (sold == 0)
            return null;

        return decimal.Ceiling(
            stockQuantity * (decimal)SalesPeriodDays / sold * 10) / 10;
    }

    private static long CalculateSuggestedQuantity(StockAlertData data)
    {
        var suggested = data.ReorderLevel
            + Math.Max(1L, data.Sold)
            - data.StockQuantity
            - data.Incoming;

        return Math.Clamp(suggested, 0, int.MaxValue);
    }
}