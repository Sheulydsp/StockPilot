using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize, Route("api/shipping")]
public sealed class ShippingController(InventoryDbContext db) : ControllerBase
{
    public record Rates(decimal Standard, decimal? Express, decimal? FreeFrom);

    [HttpGet, ResponseCache(NoStore = true)]
    public async Task<IActionResult> Get(CancellationToken token) =>
        Ok(await db.ShippingRates.AsNoTracking().SingleAsync(token));

    [HttpPut, Authorize(Roles = StockPilotRoles.Admin)]
    public async Task<IActionResult> Save(Rates input, CancellationToken token)
    {
        static bool Valid(decimal? amount) => amount == null ||
            amount is >= 0 and <= 999999 && decimal.Round(amount.Value, 2) == amount;
        if (!Valid(input.Standard) || !Valid(input.Express) || !Valid(input.FreeFrom))
            return Problem(statusCode:400, detail:"Enter amounts between $0 and $999,999 with up to two decimal places.");
        var rates = await db.ShippingRates.SingleAsync(token);
        rates.Standard = input.Standard;
        rates.Express = input.Express;
        rates.FreeFrom = input.FreeFrom;
        await db.SaveChangesAsync(token);
        return Ok(rates);
    }
}
