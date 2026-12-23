using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize(Roles = StockPilotRoles.Management)]
[Route("api/returns")]
public sealed class ReturnsController(IReturnRepository returns) : ControllerBase
{
    public sealed record ReturnRequest([Required, Range(0, int.MaxValue)] int? Version,
        [Required, MaxLength(300)] string Reason, [Required] IReadOnlyList<ReturnItem> Items);

    [HttpGet]
    public Task<PagedResult<ReturnSale>> List([FromQuery] StockPilot.Api.Contracts.HistoryPageRequest q,
        CancellationToken token, bool returnedOnly = false) =>
        returns.ListAsync(q.Search, returnedOnly, q.Page, q.PageSize, token, q.Filter());

    [HttpPost("{saleId:int}")]
    public async Task<ActionResult<ReturnSale>> Record(int saleId, ReturnRequest request, CancellationToken token)
    {
        try
        {
            return Ok(await returns.RecordAsync(saleId, request.Version!.Value, request.Reason, request.Items,
                User.FindFirstValue(ClaimTypes.NameIdentifier)!, User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", token));
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, detail: ex.Message); }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, detail: ex.Message); }
        catch (StockConflictException)
        {
            return Problem(statusCode: 409, detail: "Sale or stock changed. Refresh and review prior returns before retrying.");
        }
    }
}
