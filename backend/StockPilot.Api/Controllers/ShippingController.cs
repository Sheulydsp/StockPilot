using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Application.Shipping;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/shipping")]
public sealed class ShippingController(
    IShippingService shipping) : ControllerBase
{
    public record Rates(
        decimal Standard,
        decimal? Express,
        decimal? FreeFrom);

    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Get(
        CancellationToken token) =>
        Ok(await shipping.GetAsync(token));

    [HttpPut]
    [Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> Save(
        Rates input,
        CancellationToken token)
    {
        var command = new UpdateShippingRatesCommand(
            input.Standard,
            input.Express,
            input.FreeFrom);

        try
        {
            return Ok(
                await shipping.UpdateAsync(command, token));
        }
        catch (ArgumentException ex)
        {
            return Problem(
                statusCode: 400,
                detail: ex.Message);
        }
    }
}