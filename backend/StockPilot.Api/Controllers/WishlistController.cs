using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Customers;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Customer)]
[Route("api/customer/wishlist")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WishlistController(InventoryDbContext db) : ControllerBase
{
    private string CustomerId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private IQueryable<WishlistItem> Mine => db.WishlistItems.Where(w => w.CustomerId == CustomerId);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token) =>
        Ok(await Mine.Where(w => w.Product.IsActive).OrderByDescending(w => w.SavedUtc).ThenBy(w => w.ProductId)
            .Select(w => w.Product).Select(p => new {
                p.Id, p.Sku, p.Name, p.Description, p.UnitPrice, p.PhotoVersion, p.CategoryId,
                CategoryName = p.Category == null ? null : p.Category.Name, Available = p.StockQuantity > 0
            }).ToArrayAsync(token));

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Save(int id, CancellationToken token)
    {
        if (!await db.Products.AnyAsync(p => p.Id == id && p.IsActive, token)) return NotFound();
        if (await Mine.AnyAsync(w => w.ProductId == id, token)) return NoContent();
        db.WishlistItems.Add(new WishlistItem { CustomerId = CustomerId, ProductId = id });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException)
        {
            if (!await Mine.AnyAsync(w => w.ProductId == id, token)) throw;
        }
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Remove(int id, CancellationToken token)
    {
        await Mine.Where(w => w.ProductId == id).ExecuteDeleteAsync(token);
        return NoContent();
    }
}
