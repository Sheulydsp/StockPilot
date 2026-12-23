using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Api.Controllers;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/analytics")]
[Authorize(Roles = StockPilotRoles.Management)]
public sealed class AnalyticsController(InventoryDbContext database) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AnalyticsDto>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken cancellationToken)
    {
        var end = to ?? DateOnly.FromDateTime(DateTime.UtcNow);
        var start = from ?? end.AddDays(-29);
        if (start > end) return BadRequest(new ProblemDetails { Title = "Invalid date range", Detail = "The start date must be on or before the end date." });
        var startUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endUtc = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var sales = await database.Sales.AsNoTracking()
            .Where(sale => sale.CreatedUtc >= startUtc && sale.CreatedUtc < endUtc &&
                (sale.CustomerOrder == null || sale.CustomerOrder.Status != "Cancelled" && sale.CustomerOrder.PaymentStatus != "Pending"))
            .Include(sale => sale.Items)
            .ToListAsync(cancellationToken);
        var lines = sales.SelectMany(sale => sale.Items).ToArray();
        var bestSellers = lines.Where(line => line.Quantity > line.ReturnedQuantity)
            .GroupBy(line => line.ProductName)
            .Select(group => new BestSellerDto(group.Key, group.Sum(line => line.Quantity - line.ReturnedQuantity), group.Sum(line => line.UnitPrice * (line.Quantity - line.ReturnedQuantity))))
            .OrderByDescending(item => item.Quantity).ThenBy(item => item.ProductName).Take(5).ToArray();
        var lowStock = await database.Products.AsNoTracking()
            .Where(product => product.IsActive && product.StockQuantity <= product.ReorderLevel)
            .OrderBy(product => product.StockQuantity).ThenBy(product => product.Name)
            .Select(product => new LowStockDto(product.Name, product.Sku, product.StockQuantity, product.ReorderLevel))
            .Take(10).ToArrayAsync(cancellationToken);
        var refunds = lines.Sum(line => line.ReturnedQuantity * line.UnitPrice);
        var revenue = sales.Sum(sale => sale.Total) - refunds;
        return Ok(new AnalyticsDto(start, end, sales.Count, revenue,
            lines.Sum(line => line.Quantity - line.ReturnedQuantity), refunds, lines.Sum(line => line.ReturnedQuantity), bestSellers, lowStock));
    }
}

public sealed record AnalyticsDto(DateOnly From, DateOnly To, int OrderCount, decimal Revenue, int UnitsSold, decimal Refunds, int UnitsReturned,
    IReadOnlyList<BestSellerDto> BestSellers, IReadOnlyList<LowStockDto> LowStock);
public sealed record BestSellerDto(string ProductName, int Quantity, decimal Revenue);
public sealed record LowStockDto(string ProductName, string Sku, int InStock, int ReorderLevel);
