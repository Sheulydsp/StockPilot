using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Api.Services;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Controllers;

[ApiController]
[Route("api/documents")]
[Authorize(Roles = StockPilotRoles.Management + "," + StockPilotRoles.Customer)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DocumentsController(InventoryDbContext database, SalesPdf pdf) : ControllerBase
{
    private IQueryable<Sale> VisibleSales()
    {
        var sales = database.Sales.AsNoTracking().Include(s => s.CustomerOrder).Include(s => s.Items).AsQueryable();
        if (User.IsManagement()) return sales;
        var customer = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return sales.Where(s => s.CustomerOrder != null && s.CustomerOrder.CustomerId == customer);
    }

    [HttpGet("orders/{id:int}/invoice.pdf")]
    public async Task<IActionResult> Invoice(int id, CancellationToken token)
    {
        var sale = await VisibleSales().SingleOrDefaultAsync(s => s.CustomerOrder != null &&
            s.CustomerOrder.Id == id && s.CustomerOrder.Status != "Cancelled" && s.CustomerOrder.PaymentStatus != "Pending", token);
        if (sale is null) return NotFound();
        return File(pdf.Invoice(sale), "application/pdf", $"Invoice-{sale.OrderNumber}.pdf");
    }

    [HttpGet("sales/{id:int}/receipt.pdf")]
    [Authorize(Roles = StockPilotRoles.Management)]
    public async Task<IActionResult> Receipt(int id, CancellationToken token)
    {
        var sale = await VisibleSales().SingleOrDefaultAsync(s => s.Id == id && s.CustomerOrder == null, token);
        if (sale is null) return NotFound();
        Response.Headers.ContentDisposition = $"inline; filename=\"Receipt-{sale.OrderNumber}.pdf\"";
        return File(pdf.Receipt(sale), "application/pdf");
    }

    [HttpGet("returns/{id:int}/credit-note.pdf")]
    public async Task<IActionResult> CreditNote(int id, CancellationToken token)
    {
        var sale = await VisibleSales().Include(s => s.Returns.Where(r => r.Id == id))
            .ThenInclude(r => r.Lines).AsSplitQuery()
            .SingleOrDefaultAsync(s => s.Returns.Any(r => r.Id == id), token);
        if (sale is null) return NotFound();
        return File(pdf.CreditNote(sale, sale.Returns.Single()), "application/pdf", $"Credit-note-CN-{id:D6}.pdf");
    }
}
