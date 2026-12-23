using StockPilot.Application.Products;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Common;
using StockPilot.Application.Purchasing;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize(Roles = StockPilotRoles.Operations)]
[Route("api/purchase-orders")]
public sealed class PurchaseOrdersController(IPurchasingService purchasing) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<PurchaseOrderDto>> List([FromQuery] StockPilot.Api.Contracts.HistoryPageRequest q,
        CancellationToken token) =>
        purchasing.GetPurchaseOrdersAsync(q.Search, q.Page, q.PageSize, token, q.Filter());

    public sealed record Receipt([Required, Range(0, int.MaxValue)] int? Version,
        [Required] IReadOnlyList<ReceivePurchaseOrderLineCommand> Items);

    [HttpPost("{id:int}/receipts")]
    public async Task<ActionResult<PurchaseOrderDto>> Receive(int id, Receipt request, CancellationToken token)
    {
        try
        {
            return Ok(await purchasing.ReceivePurchaseOrderAsync(id, new(request.Version!.Value, request.Items),
                User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", token));
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, detail: ex.Message); }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, detail: ex.Message); }
        catch (StockConflictException)
        {
            return Problem(statusCode: 409, detail: "Stock or order status changed. Refresh the order and check the remaining quantities.");
        }
    }

    [HttpPost]
    public async Task<ActionResult<PurchaseOrderDto>> Create(CreatePurchaseOrderCommand command, CancellationToken token)
    {
        try
        {
            var order = await purchasing.CreatePurchaseOrderAsync(command,
                User.FindFirstValue(ClaimTypes.NameIdentifier)!,
                User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", token);
            return StatusCode(StatusCodes.Status201Created, order);
        }
        catch (ArgumentException ex) { return Problem(statusCode: 400, detail: ex.Message); }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, detail: ex.Message); }
        catch (InactiveSupplierException ex) { return Problem(statusCode: 409, detail: ex.Message); }
        catch (OverflowException) { return Problem(statusCode: 400, detail: "Order total is too large."); }
    }
}
