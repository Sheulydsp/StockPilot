using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Api.Contracts;
using StockPilot.Api.Services;
using StockPilot.Application.Coupons;
using StockPilot.Application.Sales;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/coupons")]
public sealed class CouponsController(
    ICouponService coupons,
    ITestGateway gateway) : ControllerBase
{
    public record CreateCoupon(
        [Required, RegularExpression("^[a-zA-Z0-9_-]{3,32}$")]
        string Code,
        bool Percentage,
        decimal Value,
        decimal Minimum,
        DateTimeOffset? ExpiresUtc,
        [Range(1, int.MaxValue)]
        int? UsageLimit);

    public record Preview(
        [Required, MaxLength(32)]
        string Code,
        [Required, MinLength(1), MaxLength(500)]
        CreateSaleLineRequest[] Items);

    [HttpGet]
    [Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> List(
        CancellationToken token) =>
        Ok(await coupons.ListAsync(token));

    [HttpPost]
    [Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> Create(
        CreateCoupon input,
        CancellationToken token)
    {
        var command = new CreateCouponCommand(
            input.Code,
            input.Percentage,
            input.Value,
            input.Minimum,
            input.ExpiresUtc,
            input.UsageLimit);

        try
        {
            var created = await coupons.TryCreateAsync(
                command,
                token);

            return created is null
                ? Problem(
                    statusCode: 409,
                    detail: "This code already exists.")
                : Ok(created);
        }
        catch (ArgumentException ex)
        {
            return Problem(
                statusCode: 400,
                detail: ex.Message);
        }
    }

    [HttpPut("{code}/active")]
    [Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> Toggle(
        string code,
        [FromBody] bool active,
        CancellationToken token)
    {
        var found = await coupons.TrySetActiveAsync(
            code,
            active,
            token);

        return found
            ? NoContent()
            : NotFound();
    }

    [HttpPost("preview")]
    [Authorize(Roles = StockPilotRoles.Customer)]
    public async Task<IActionResult> Quote(
        Preview input,
        CancellationToken token)
    {
        var query = new PreviewCouponQuery(
            input.Code,
            input.Items
                .Select(item => new SaleLineCommand(
                    item.ProductId,
                    item.Quantity))
                .ToArray());

        try
        {
            var preview = await coupons.PreviewAsync(
                query,
                token);

            if (gateway.Enabled &&
                preview.Total > 999999.99m)
            {
                return Problem(
                    statusCode: 400,
                    detail: "Stripe test totals must be between $0.50 and $999,999.99.");
            }

            return Ok(preview);
        }
        catch (ArgumentException ex)
        {
            return Problem(
                statusCode: 400,
                detail: ex.Message);
        }
        catch (Exception ex)
            when (ex is KeyNotFoundException
                or InvalidOperationException)
        {
            return Problem(
                statusCode: 400,
                detail: "One or more products are unavailable in this quantity.");
        }
    }
}