using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Purchasing;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class StockReceivingApiTests
{
    [Fact]
    public async Task Receipts_ValidateWholeDeliveryAndApplyEachVersionOnce()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@example.test", password = "AdminPassword123"
        })).EnsureSuccessStatusCode();
        var supplier = await (await client.PostAsJsonAsync("/api/suppliers", new { name = "Test Supply" }))
            .Content.ReadFromJsonAsync<SupplierDto>();
        var products = (await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products"))!.Items;
        var command = new CreatePurchaseOrderCommand(supplier!.Id,
            products.Take(2).Select(p => new PurchaseOrderLineCommand(p.Id, 10, 2m)).ToArray());
        var order = await (await client.PostAsJsonAsync("/api/purchase-orders", command))
            .Content.ReadFromJsonAsync<PurchaseOrderDto>();
        var url = $"/api/purchase-orders/{order!.Id}/receipts";
        var first = new ReceivePurchaseOrderLineCommand(order.Items[0].Id, 3);
        var second = new ReceivePurchaseOrderLineCommand(order.Items[1].Id, 10);
        Task<HttpResponseMessage> Receive(int version, params ReceivePurchaseOrderLineCommand[] items) =>
            client.PostAsJsonAsync(url, new { version, items });

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url, new { items = new[] { first } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(0, first, first)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(0, first with { Quantity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(0, first with { LineId = -1 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(0, first, second with { Quantity = 11 })).StatusCode);

        var partial = await (await Receive(0, first)).Content.ReadFromJsonAsync<PurchaseOrderDto>();
        Assert.Equal("Partially received", partial!.Status);
        Assert.Equal(7, partial.Items[0].RemainingQuantity);
        Assert.Equal(10, partial.Items[1].RemainingQuantity);
        Assert.Equal(HttpStatusCode.Conflict, (await Receive(0, first)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Receive(1, first with { Quantity = 8 })).StatusCode);
        var product = products.Single(p => p.Id == partial.Items[0].ProductId);
        Assert.Equal(product.StockQuantity + 3,
            (await client.GetFromJsonAsync<ProductDto>($"/api/products/{product.Id}"))!.StockQuantity);

        var completed = await (await Receive(partial.Version, first with { Quantity = 7 }, second))
            .Content.ReadFromJsonAsync<PurchaseOrderDto>();
        Assert.Equal("Received", completed!.Status);
        Assert.All(completed.Items, line => Assert.Equal(0, line.RemainingQuantity));
        Assert.Equal(HttpStatusCode.Conflict, (await Receive(completed.Version, first)).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(2m, (await db.Products.FindAsync(product.Id))!.UnitCost);
        foreach (var before in products.Take(2))
            Assert.Equal(before.StockQuantity + 10, (await db.Products.FindAsync(before.Id))!.StockQuantity);
        Assert.Equal(3, await db.AuditEntries.CountAsync(x => x.Action == "Stock received" && x.EntityId == order.Id));
        Assert.Equal(3, await db.AuditEntries.CountAsync(x => x.Action == "Purchase order receipt"));
    }
}
