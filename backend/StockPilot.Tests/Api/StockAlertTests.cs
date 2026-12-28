using System.Net.Http.Json;
using System.Text.Json;
using StockPilot.Application.StockAlerts.DTOs;
using StockPilot.Application.Common;
using StockPilot.Application.Purchasing;

namespace StockPilot.Tests.Api;

public sealed class StockAlertTests
{
    [Fact]
    public async Task ShortagesAccountForDemandAndIncomingStockAndClearAfterReceipt()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        const string path = "/api/admin/stock-alerts";
        async Task<StockAlertDto> Mug() => Assert.Single((await client.GetFromJsonAsync<PagedResult<StockAlertDto>>(path + "?search=mug"))!.Items);
        var initial = await Mug();
        Assert.Null(initial.DaysLeft);
        Assert.Equal(4, initial.Suggested);
        Assert.Null(initial.SupplierId);
        (await client.PostAsJsonAsync("/api/sales", new { items = new[] { new { productId = initial.Id, quantity = 2 } } })).EnsureSuccessStatusCode();
        var sold = await Mug();
        Assert.Equal(15m, sold.DaysLeft);
        Assert.Equal(7, sold.Suggested);
        var supplier = (await (await client.PostAsJsonAsync("/api/suppliers", new { name = "Mug Supply" })).Content.ReadFromJsonAsync<SupplierDto>())!;
        var order = (await (await client.PostAsJsonAsync("/api/purchase-orders", new CreatePurchaseOrderCommand(supplier.Id,
            [new PurchaseOrderLineCommand(initial.Id, 7, 4.75m)]))).Content.ReadFromJsonAsync<PurchaseOrderDto>())!;
        Assert.Equal(0, (await Mug()).Suggested);
        async Task Receive(int version, int quantity) => (await client.PostAsJsonAsync($"/api/purchase-orders/{order.Id}/receipts",
            new { version, items = new[] { new ReceivePurchaseOrderLineCommand(order.Items[0].Id, quantity) } })).EnsureSuccessStatusCode();
        await Receive(0, 2);
        var partial = await Mug();
        Assert.Equal(5, partial.Incoming);
        Assert.Equal(0, partial.Suggested);
        Assert.Equal("Mug Supply", partial.Supplier);
        Assert.Equal(4.75m, partial.UnitCost);
        await Receive(1, 5);
        Assert.Empty((await client.GetFromJsonAsync<PagedResult<StockAlertDto>>(path))!.Items);
        Assert.Equal(JsonValueKind.Null, (await client.GetFromJsonAsync<JsonElement>("/api/admin/notifications")).GetProperty("stock").ValueKind);
        (await client.PostAsJsonAsync("/api/sales", new { items = new[] { new { productId = initial.Id, quantity = 8 } } })).EnsureSuccessStatusCode();
        var empty = Assert.Single((await client.GetFromJsonAsync<PagedResult<StockAlertDto>>(path + "?status=out"))!.Items);
        Assert.Equal(0m, empty.DaysLeft);
        Assert.Equal(16, empty.Suggested);
        Assert.Equal(1, (await client.GetFromJsonAsync<JsonElement>("/api/admin/notifications")).GetProperty("stock").GetProperty("out").GetInt32());
    }
}
