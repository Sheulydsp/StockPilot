using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Common;
using StockPilot.Application.StockAlerts.DTOs;
using StockPilot.Application.StockAlerts.Interfaces;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize(Roles = StockPilotRoles.Operations)]
[Route("api/admin/stock-alerts")]
public sealed class StockAlertsController(
    IStockAlertService stockAlertService) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<StockAlertDto>> List(
        CancellationToken token,
        [Range(1, 1000000)] int page = 1,
        [Range(1, 100)] int pageSize = 10,
        [MaxLength(100)] string? search = null,
        [RegularExpression("^(low|out)$")] string? status = null,
        int? productId = null)
    {
        return await stockAlertService.GetAlertsAsync(
            page,
            pageSize,
            search,
            status,
            productId,
            token);
    }
}