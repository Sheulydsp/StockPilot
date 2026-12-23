using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Api.Contracts;
using StockPilot.Api.Services;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Route("api/coupons")]
public sealed class CouponsController(InventoryDbContext db, ITestGateway gateway) : ControllerBase
{
    public record CreateCoupon([Required, RegularExpression("^[a-zA-Z0-9_-]{3,32}$")] string Code,
        bool Percentage, decimal Value, decimal Minimum, DateTimeOffset? ExpiresUtc, [Range(1,int.MaxValue)] int? UsageLimit);
    public record Preview([Required, MaxLength(32)] string Code,
        [Required, MinLength(1), MaxLength(500)] CreateSaleLineRequest[] Items);

    [HttpGet, Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> List(CancellationToken token) =>
        Ok(await db.Coupons.AsNoTracking().OrderBy(c => c.Code).ToArrayAsync(token));

    [HttpPost, Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> Create(CreateCoupon input, CancellationToken token)
    {
        if (input.Value <= 0 || input.Value > 999999999 || input.Percentage && input.Value >= 100 ||
            input.Minimum is < 0 or > 999999999 || decimal.Round(input.Value,2) != input.Value ||
            decimal.Round(input.Minimum,2) != input.Minimum || input.ExpiresUtc <= DateTimeOffset.UtcNow)
            return Problem(statusCode: 400, detail: "Check the amounts and expiration. Percentages must be below 100 and amounts allow two decimal places.");
        var code = input.Code.ToUpperInvariant();
        var row = new Coupon { Code = code, Percentage = input.Percentage, Value = input.Value,
            Minimum = input.Minimum, ExpiresUtc = input.ExpiresUtc?.UtcDateTime, UsageLimit = input.UsageLimit };
        db.Coupons.Add(row);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        {
            if (!await db.Coupons.AnyAsync(c => c.Code == code, token)) throw;
            return Problem(statusCode:409, detail:"This code already exists.");
        }
        return Ok(row);
    }

    [HttpPut("{code}/active"), Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> Toggle(string code, [FromBody] bool active, CancellationToken token)
    {
        var changed = await db.Coupons.Where(c => c.Code == code)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Active, active), token);
        return changed == 0 ? NotFound() : NoContent();
    }

    [HttpPost("preview"), Authorize(Roles = StockPilotRoles.Customer)]
    public async Task<IActionResult> Quote(Preview input, CancellationToken token)
    {
        var coupon = await db.Coupons.FindAsync([input.Code.Trim().ToUpperInvariant()], token);
        if (coupon == null) return Problem(statusCode:400, detail:"Unknown coupon code.");
        var ids = input.Items.Select(i => i.ProductId).ToArray();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.IsActive).ToDictionaryAsync(p => p.Id, token);
        var lines = new List<SaleLine>();
        foreach (var group in input.Items.GroupBy(i => i.ProductId))
        {
            var quantity = group.Sum(i => (long)i.Quantity);
            if (!products.TryGetValue(group.Key, out var p) || p.StockQuantity < quantity)
                return Problem(statusCode:400, detail:"One or more products are unavailable in this quantity.");
            lines.Add(new SaleLine(p.Id, p.Sku, p.Name, (int)quantity, p.UnitPrice));
        }
        var sale = new Sale(lines);
        try { sale.ApplyCoupon(coupon); }
        catch (ArgumentException ex) { return Problem(statusCode:400, detail:ex.Message); }
        if (gateway.Enabled && sale.Total > 999999.99m)
            return Problem(statusCode:400, detail:"Stripe test totals must be between $0.50 and $999,999.99.");
        return Ok(new { coupon.Code, sale.Discount, sale.Total });
    }
}
