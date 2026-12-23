using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Api.Controllers;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class ReturnsApiTests
{
    [Fact]
    public async Task PartialAndFullReturns_RestoreOnceAndReduceAnalyticsAtOriginalPrice()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        var products = (await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products"))!.Items.Take(2).ToArray();
        var sale = await client.PostAsJsonAsync("/api/sales", new { items = products.Select(p => new { productId = p.Id, quantity = 3 }) });
        sale.EnsureSuccessStatusCode();
        var row = Assert.Single((await client.GetFromJsonAsync<PagedResult<ReturnSale>>("/api/returns"))!.Items);
        var first = row.Items.Single(l => l.Sku == products[0].Sku);
        var second = row.Items.Single(l => l.Sku == products[1].Sku);
        var item = new ReturnItem(first.Id, 1);
        Task<HttpResponseMessage> Return(int version, params ReturnItem[] items) =>
            client.PostAsJsonAsync($"/api/returns/{row.Id}", new { version, reason = "Wrong size", items });

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        await db.Products.Where(p => p.Id == products[0].Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.UnitPrice, 99m));
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(0, item, item)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(0, item, new ReturnItem(second.Id, 4))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(0, new ReturnItem(-1, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(0, item with { Quantity = 0 })).StatusCode);
        var partial = await Return(0, item);
        partial.EnsureSuccessStatusCode();
        var result = await partial.Content.ReadFromJsonAsync<ReturnSale>();
        Assert.Equal(products[0].UnitPrice, Assert.Single(result!.Returns).Amount);
        Assert.Equal(HttpStatusCode.Conflict, (await Return(0, item)).StatusCode);
        var metrics = await client.GetFromJsonAsync<AnalyticsDto>("/api/analytics");
        Assert.Equal(5, metrics!.UnitsSold);
        Assert.Equal(row.Total - first.UnitPrice, metrics.Revenue);
        Assert.Equal(first.UnitPrice, metrics.Refunds);
        Assert.Equal(5, metrics.BestSellers.Sum(x => x.Quantity));
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(1, item with { Quantity = 3 })).StatusCode);
        (await Return(1, item with { Quantity = 2 }, new ReturnItem(second.Id, 3))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await Return(2, item)).StatusCode);
        var history = await client.GetFromJsonAsync<PagedResult<ReturnSale>>("/api/returns?returnedOnly=true&search=" + row.OrderNumber);
        Assert.Equal(row.Total, Assert.Single(history!.Items).Returns.Sum(x => x.Amount));
        foreach (var p in products) Assert.Equal(p.StockQuantity, (await db.Products.FindAsync(p.Id))!.StockQuantity);
        Assert.Equal(2, await db.AuditEntries.CountAsync(x => x.Action == "Refund recorded"));
        metrics = await client.GetFromJsonAsync<AnalyticsDto>("/api/analytics");
        Assert.Equal(0m, metrics!.Revenue);
        Assert.Empty(metrics.BestSellers);
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Placed")]
    [InlineData("Processing")]
    [InlineData("Shipped")]
    public async Task OnlyShippedCustomerOrdersCanBeReturned(string status)
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var product = await db.Products.OrderBy(p => p.Id).FirstAsync();
        var sale = new Sale([new SaleLine(product.Id, product.Sku, product.Name, 1, product.UnitPrice)]);
        var order = sale.PlaceForCustomer("abc", "shop@example.test", "Customer", "Street", "City", "1234");
        if (status == "Shipped") order.UpdateStatus("Processing");
        order.UpdateStatus(status);
        db.Sales.Add(sale);
        await db.SaveChangesAsync();
        var response = await client.PostAsJsonAsync($"/api/returns/{sale.Id}", new
        {
            version = 0, reason = "Returned", items = new[] { new ReturnItem(sale.Items[0].Id, 1) }
        });
        Assert.Equal(status == "Shipped" ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
    }
}
