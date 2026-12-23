using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Products;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize, Route("api/categories")]
public sealed class CategoriesController(InventoryDbContext db) : ControllerBase
{
    public sealed record Input([Required, StringLength(80)] string Name);

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token)
    {
        var admin = User.IsOperations();
        var rows = await db.Categories.OrderBy(c => c.Name).Select(c => new {
            c.Id, c.Name, Count = db.Products.Count(p => p.CategoryId == c.Id && (admin || p.IsActive))
        }).ToArrayAsync(token);
        return Ok(admin ? rows : rows.Where(c => c.Count > 0));
    }

    [HttpPost, Authorize(Roles = StockPilotRoles.Operations)]
    public Task<IActionResult> Create(Input input, CancellationToken token) => Save(null, input, token);

    [HttpPut("{id:int}"), Authorize(Roles = StockPilotRoles.Operations)]
    public Task<IActionResult> Rename(int id, Input input, CancellationToken token) => Save(id, input, token);

    private async Task<IActionResult> Save(int? id, Input input, CancellationToken token)
    {
        var category = id.HasValue ? await db.Categories.FindAsync([id.Value], token) : new Category(input.Name);
        if (category == null) return NotFound();
        if (id.HasValue) category.Rename(input.Name);
        else db.Categories.Add(category);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { return Problem(statusCode: 409, detail: "Could not save this category. Check for a duplicate name."); }
        return Ok(new { category.Id, category.Name });
    }

    [HttpDelete("{id:int}"), Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<IActionResult> Delete(int id, CancellationToken token)
    {
        var category = await db.Categories.FindAsync([id], token);
        if (category == null) return NotFound();
        db.Categories.Remove(category);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { return Problem(statusCode: 409, detail: "Reassign all products in this category before deleting it."); }
        return NoContent();
    }

    [HttpGet("~/api/products/{id:int}/photo/{version:guid}")]
    public async Task<IActionResult> Photo(int id, Guid version, CancellationToken token)
    {
        var admin = User.IsOperations();
        var bytes = await db.ProductPhotos.Where(p => p.ProductId == id && p.Product.PhotoVersion == version &&
            (admin || p.Product.IsActive)).Select(p => p.Content).SingleOrDefaultAsync(token);
        if (bytes == null) return NotFound();
        Response.Headers.CacheControl = "private, no-cache";
        return File(bytes, "image/jpeg", null, null, new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{version}\""));
    }
}
