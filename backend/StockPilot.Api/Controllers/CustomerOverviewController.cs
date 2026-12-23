using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController, Authorize(Roles = StockPilotRoles.Customer)]
[Route("api/customer/overview")]
public sealed class CustomerOverviewController(InventoryDbContext db, ISalesService sales) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken token)
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(id)) return Unauthorized();
        var orders = db.CustomerOrders.AsNoTracking().Where(o => o.CustomerId == id);
        var recent = await sales.GetCustomerOrdersAsync(id, 1, 5, "", "date", true, token);
        var purchases = orders.Where(o => o.Status != "Cancelled" && o.PaymentStatus != "Pending")
            .SelectMany(o => o.Sale.Items, (o, line) => new { line.ProductId, o.CreatedUtc })
            .GroupBy(l => l.ProductId)
            .Select(g => new { ProductId = g.Key, Last = g.Max(l => l.CreatedUtc) });
        var products = await (from purchase in purchases
            join p in db.Products on purchase.ProductId equals p.Id
            where p.IsActive
            orderby purchase.Last descending, p.Id
            select new { p.Id, p.Name, p.Sku, p.Description, p.UnitPrice, p.PhotoVersion, CategoryName = p.Category == null ? null : p.Category.Name, Available = p.StockQuantity > 0 })
            .Take(4).ToArrayAsync(token);
        return Ok(new {
            Total = recent.TotalCount, Orders = recent.Items, Products = products,
            Active = await orders.CountAsync(o => o.Status == "Placed" || o.Status == "Processing" || o.Status == "Shipped", token),
            Pending = await db.ReturnRequests.CountAsync(r => r.Sale.CustomerOrder != null &&
                r.Sale.CustomerOrder.CustomerId == id && r.Status == "Pending", token)
        });
    }
}
