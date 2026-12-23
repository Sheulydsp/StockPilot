using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;
using Xunit;

namespace StockPilot.Tests.Api;

public sealed class DocumentsApiTests
{
    private static async Task<byte[]> Pdf(HttpClient client, string url, string disposition)
    {
        using var result = await client.GetAsync(url);
        result.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", result.Content.Headers.ContentType?.MediaType);
        Assert.Equal(disposition, result.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(result.Headers.CacheControl?.NoStore);
        var bytes = await result.Content.ReadAsByteArrayAsync();
        Assert.True(bytes.AsSpan().StartsWith("%PDF-"u8));
        return bytes;
    }

    [Fact]
    public async Task Documents_AreScopedToOwnerAndAdmin_AndReflectRecordedRefunds()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        using var owner = factory.CreateClient();
        using var other = factory.CreateClient();
        const string invoice = "/api/documents/orders/1/invoice.pdf";
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync(invoice)).StatusCode);
        foreach (var (client, email) in new[] { (owner, "owner@example.test"), (other, "other@example.test") })
        {
            var auth = new { email, password = "Customer123" };
            (await client.PostAsJsonAsync("/api/auth/register", auth)).EnsureSuccessStatusCode();
            var token = await AuthorizationApiTests.ConfirmEmailAsync(factory, email);
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/auth/login", auth)).EnsureSuccessStatusCode();
        }
        (await admin.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        var response = await owner.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = 1, quantity = 3 } }, recipientName = "Åsa Sørensen",
            addressLine = "1 Main Street", city = "Oslo", postalCode = "0001"
        });
        var order = (await response.Content.ReadFromJsonAsync<CustomerOrderDto>())!;
        Assert.Equal(1, order.Id);
        await Pdf(owner, invoice, "attachment");
        await Pdf(admin, invoice, "attachment");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(invoice)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/api/orders/1/status", new { status = "Delivered" })).StatusCode);
        foreach (var status in new[] { "Processing", "Shipped", "Delivered" })
            (await admin.PutAsJsonAsync("/api/orders/1/status", new { status })).EnsureSuccessStatusCode();
        var refund = await admin.PostAsJsonAsync("/api/returns/1", new
        {
            version = 0, reason = "Partial return", items = new[] { new ReturnItem(order.Items.Single().Id, 1) }
        });
        refund.EnsureSuccessStatusCode();
        var mine = await owner.GetFromJsonAsync<StockPilot.Application.Common.PagedResult<CustomerOrderDto>>("/api/orders/mine");
        var credit = $"/api/documents/returns/{Assert.Single(mine!.Items.Single().CreditNoteIds)}/credit-note.pdf";
        await Pdf(owner, credit, "attachment");
        await Pdf(admin, credit, "attachment");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(credit)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/documents/sales/1/receipt.pdf")).StatusCode);
        var sale = await admin.PostAsJsonAsync("/api/sales", new { items = new[] { new { productId = 1, quantity = 2 } } });
        var receipt = $"/api/documents/sales/{(await sale.Content.ReadFromJsonAsync<SaleReceiptDto>())!.Id}/receipt.pdf";
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync(receipt)).StatusCode);
        await Pdf(admin, receipt, "inline");
    }

    [Fact]
    public async Task LargeInvoice_RendersAndCancelledOrdersCannotBeInvoiced()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var sale = new Sale(Enumerable.Range(1, 80).Select(i =>
            new SaleLine(i, $"SKU-{i}", $"Long product {i} " + new string('x', 90), 5, 24.99m)).ToArray());
        var order = sale.PlaceForCustomer("test", "demo@example.test", "Demo Customer", "1 Test Street", "Oslo", "0001");
        db.Sales.Add(sale);
        await db.SaveChangesAsync();
        var url = $"/api/documents/orders/{order.Id}/invoice.pdf";
        var bytes = await Pdf(client, url, "attachment");
        Assert.True(System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"/Type\s*/Page\b").Count > 1);
        order.UpdateStatus("Cancelled");
        await db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url)).StatusCode);
    }
}
