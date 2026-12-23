using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Common;
using StockPilot.Application.Purchasing;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/suppliers")]
[Authorize(Roles = StockPilotRoles.Operations)]
public sealed class SuppliersController(IPurchasingService purchasing) : ControllerBase
{
    public sealed record Details([Required, MaxLength(120)] string Name,
        [EmailAddress, MaxLength(254)] string? Email, [Phone, MaxLength(40)] string? Phone);
    public sealed record Activation([Required] bool? IsActive);

    private string ActorId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private string ActorEmail => User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "";

    [HttpGet]
    public Task<PagedResult<SupplierDto>> List(CancellationToken token, [MaxLength(254)] string? search = null,
        bool? active = null, [Range(1, 20000000)] int page = 1, [Range(1, 100)] int pageSize = 10) =>
        purchasing.GetSuppliersAsync(search, active, page, pageSize, token);

    [HttpPost]
    public Task<IActionResult> Create(Details request, CancellationToken token) =>
        Save(() => purchasing.CreateSupplierAsync(new(request.Name, request.Email, request.Phone), ActorId, ActorEmail, token), 201);

    [HttpPut("{id:int}")]
    public Task<IActionResult> Update(int id, Details request, CancellationToken token) =>
        Save(() => purchasing.UpdateSupplierAsync(id, new(request.Name, request.Email, request.Phone), ActorId, ActorEmail, token));

    [HttpPut("{id:int}/activation")]
    public Task<IActionResult> Activate(int id, Activation request, CancellationToken token) =>
        Save(() => purchasing.SetSupplierActiveAsync(id, request.IsActive!.Value, ActorId, ActorEmail, token));

    private async Task<IActionResult> Save(Func<Task<SupplierDto>> operation, int status = 200)
    {
        try { return StatusCode(status, await operation()); }
        catch (KeyNotFoundException ex) { return Problem(statusCode: 404, detail: ex.Message); }
        catch (DuplicateSupplierException ex) { return Problem(statusCode: 409, detail: ex.Message); }
    }
}
