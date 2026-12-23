using Microsoft.AspNetCore.SignalR;
using StockPilot.Api.Services;
using StockPilot.Domain.Sales;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize]
[Route("api/return-requests")]
public sealed class ReturnRequestsController(IReturnRequests requests, IHubContext<AdminNotificationHub> hub,
    ILogger<ReturnRequestsController> logger) : ControllerBase
{
    public sealed record Submission([Required, Range(0, int.MaxValue)] int? Version, [Required, MaxLength(300)] string Reason,
        [Required] IReadOnlyList<ReturnItem> Items);
    public sealed record VersionCheck([Required, Range(0, int.MaxValue)] int? Version);
    public sealed record Decision([Required, Range(0, int.MaxValue)] int? Version,
        [Required, RegularExpression("^(Approved|Rejected|Received|Refunded)$")] string Status,
        [MaxLength(300)] string? Reason, Dictionary<int, Inspection>? Inspection);

    private ReturnActor Actor => new(User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "");

    [HttpGet, Authorize(Roles = StockPilotRoles.Management)]
    public Task<PagedResult<RequestDto>> Queue([FromQuery] StockPilot.Api.Contracts.HistoryPageRequest q,
        CancellationToken token, int? requestId = null) =>
        requests.QueueAsync(q.Status, q.Page, token, requestId, q.PageSize, q.Search, q.Filter());

    [HttpGet("mine"), Authorize(Roles = StockPilotRoles.Customer)]
    public async Task<ActionResult<PagedResult<RequestDto>>> Mine([FromQuery] StockPilot.Api.Contracts.HistoryPageRequest q,
        CancellationToken token)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(id)) return Unauthorized();
        return Ok(await requests.QueueAsync(q.Status, q.Page, token, null, q.PageSize, q.Search, q.Filter(), id));
    }

    [HttpPost("~/api/orders/{orderId:int}/return-requests"), Authorize(Roles = StockPilotRoles.Customer)]
    public Task<IActionResult> Submit(int orderId, Submission body, CancellationToken token) =>
        Execute(() => requests.SubmitAsync(orderId, body.Version!.Value, body.Reason, body.Items, Actor, token), 201);

    [HttpPost("{id:int}/cancel"), Authorize(Roles = StockPilotRoles.Customer)]
    public Task<IActionResult> Cancel(int id, VersionCheck body, CancellationToken token) =>
        Execute(() => requests.ChangeAsync(id, body.Version!.Value, "Cancelled", null, null, Actor, token));

    [HttpPut("{id:int}"), Authorize(Roles = StockPilotRoles.Management)]
    public Task<IActionResult> Review(int id, Decision body, CancellationToken token) =>
        Execute(() => requests.ChangeAsync(id, body.Version!.Value, body.Status, body.Reason, body.Inspection, Actor, token));

    private async Task<IActionResult> Execute(Func<Task<RequestDto>> operation, int code = 200)
    {
        try
        {
            var result = await operation();
            // A delivery failure must never turn a committed change into a failed submission.
            try { await hub.Clients.All.SendAsync("ReturnsChanged"); }
            catch (Exception ex) { logger.LogWarning(ex, "Return notification delayed for {Id}", result.Id); }
            return StatusCode(code, result);
        }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, detail: ex.Message); }
        catch (ArgumentException ex) { return Problem(statusCode: 400, detail: ex.Message); }
        catch (StockConflictException) { return Problem(statusCode: 409, detail: "The order changed. Refresh and review the latest quantities."); }
    }
}
