using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Finance;
using StockPilot.Application.Finance.Commands;
using StockPilot.Application.Finance.DTOs;
using StockPilot.Application.Finance.Queries;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize(Roles = StockPilotRoles.Management)]
[Route("api/analytics/profit")]
public sealed class ProfitController(
    IProfitQueryService queryService,
    IProfitCommandService commandService) : ControllerBase
{
    public sealed record CostInput(
        [Required] decimal? UnitCost,
        decimal? PreviousCost);

    public sealed record ExpenseInput(
        [Required] DateOnly? Date,
        [Required, MaxLength(160)] string Description,
        decimal Amount);

    private AuditActor CurrentActor => new(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        User.FindFirstValue(ClaimTypes.Email)
            ?? User.Identity?.Name
            ?? "");

    // Queries

    [HttpGet]
    public async Task<ActionResult<ProfitReport>> Get(
        [FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to,
        CancellationToken token)
    {
        try
        {
            var report = await queryService.GetProfitReportAsync(
                from!.Value,
                to!.Value,
                token);

            return Ok(report);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, detail: ex.Message);
        }
    }

    [HttpGet("/api/analytics/overview")]
    public async Task<ActionResult<ProfitOverviewDto>> Overview(
        [FromQuery, Required] DateOnly? from,
        [FromQuery, Required] DateOnly? to,
        CancellationToken token)
    {
        try
        {
            var overview = await queryService.GetOverviewAsync(
                from!.Value,
                to!.Value,
                token);

            return Ok(overview);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, detail: ex.Message);
        }
    }

    // Commands

    [HttpPut("costs/{scope}/{id:int}")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> SetCost(
        string scope,
        int id,
        CostInput input,
        CancellationToken token)
    {
        try
        {
            var command = new SetCostCommand(
                scope,
                id,
                input.UnitCost!.Value,
                input.PreviousCost);

            var result = await commandService.SetCostAsync(
                command,
                CurrentActor,
                token);

            return MapResult(result);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, detail: ex.Message);
        }
    }

    [HttpPost("expenses")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> AddExpense(
        ExpenseInput input,
        CancellationToken token)
    {
        try
        {
            var command = new AddExpenseCommand(
                input.Date!.Value,
                input.Description,
                input.Amount);

            var result = await commandService.AddExpenseAsync(
                command,
                CurrentActor,
                token);

            return MapResult(result);
        }
        catch (ArgumentException ex)
        {
            return Problem(statusCode: 400, detail: ex.Message);
        }
    }

    [HttpPost("expenses/{id:int}/void")]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> Void(
        int id,
        CancellationToken token)
    {
        var command = new VoidExpenseCommand(id);

        var result = await commandService.VoidExpenseAsync(
            command,
            CurrentActor,
            token);

        return MapResult(result);
    }

    private IActionResult MapResult(ProfitCommandResult result)
    {
        return result switch
        {
            ProfitCommandResult.Success => NoContent(),

            ProfitCommandResult.NotFound => NotFound(),

            ProfitCommandResult.Conflict => Problem(
                statusCode: 409,
                detail: "The record changed. Refresh and try again."),

            _ => Problem(statusCode: 500)
        };
    }
}