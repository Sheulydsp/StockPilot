using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Application.Common;
using StockPilot.Application.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class ReturnRequestApiTests
{
    [Theory]
    [InlineData(2, 1)]
    [InlineData(1, 1)]
    [InlineData(1, 0)]
    public async Task CustomerRequests_ArePrivateAndReserveStockUntilInspectedRefund(int received, int resellable)
    {
        using var factory = new StockPilotApiFactory();
        async Task<HttpClient> Customer(string email)
        {
            var client = factory.CreateClient();
            var credentials = new { email, password = "Customer123" };
            (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
            var token = await AuthorizationApiTests.ConfirmEmailAsync(factory, email);
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/auth/login", credentials)).EnsureSuccessStatusCode();
            return client;
        }

        using var customer = await Customer("customer@example.test");
        using var other = await Customer("other@example.test");
        using var admin = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync("/api/analytics/profit/costs/products/1", new { unitCost = 5m })).EnsureSuccessStatusCode();
        var placed = await customer.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = 1, quantity = 3 } }, recipientName = "Customer",
            addressLine = "1 Main Street", city = "Oslo", postalCode = "0001"
        });
        var order = (await placed.Content.ReadFromJsonAsync<CustomerOrderDto>())!;
        var line = order.Items.Single().Id;
        var path = $"/api/orders/{order.Id}/return-requests";
        const string queue = "/api/return-requests";
        Task<HttpResponseMessage> Submit(HttpClient client, int version, int count = 2) =>
            client.PostAsJsonAsync(path, new { version, reason = "Wrong size", items = new[] { new ReturnItem(line, count) } });
        async Task<CustomerOrderDto> Mine() =>
            Assert.Single((await customer.GetFromJsonAsync<PagedResult<CustomerOrderDto>>("/api/orders/mine"))!.Items);
        async Task<RequestDto> Create(int version)
        {
            var response = await Submit(customer, version);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<RequestDto>())!;
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await Submit(customer, 0)).StatusCode);
        foreach (var status in new[] { "Processing", "Shipped" })
            (await admin.PutAsJsonAsync($"/api/orders/{order.Id}/status", new { status })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await Submit(other, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(queue)).StatusCode);
        const string inbox = "/api/customer/notifications";
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(inbox)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync("/api/customer/notification-hub/negotiate?negotiateVersion=1", null)).StatusCode);
        var notices = await customer.GetFromJsonAsync<JsonElement>(inbox);
        Assert.Equal(3, notices.GetProperty("unread").GetInt32());
        var shipped = notices.GetProperty("items")[0];
        Assert.Equal("Order shipped", shipped.GetProperty("title").GetString());
        Assert.Equal(order.OrderNumber, shipped.GetProperty("orderNumber").GetString());
        var readPath = inbox + "/" + shipped.GetProperty("id").GetInt32() + "/read";
        Assert.Empty((await other.GetFromJsonAsync<JsonElement>(inbox)).GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsync(readPath, null)).StatusCode);
        (await customer.PutAsync(readPath, null)).EnsureSuccessStatusCode();
        (await customer.PutAsync(readPath, null)).EnsureSuccessStatusCode();
        notices = await customer.GetFromJsonAsync<JsonElement>(inbox);
        Assert.Equal(2, notices.GetProperty("unread").GetInt32());
        Assert.True(notices.GetProperty("items")[0].GetProperty("isRead").GetBoolean());
        const string dashboard = "/api/customer/overview";
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(dashboard)).StatusCode);
        var empty = await other.GetFromJsonAsync<JsonElement>(dashboard);
        Assert.Equal(0, empty.GetProperty("total").GetInt32());
        Assert.Empty(empty.GetProperty("products").EnumerateArray());
        var mine = await customer.GetFromJsonAsync<JsonElement>(dashboard);
        Assert.Equal(1, mine.GetProperty("active").GetInt32());
        Assert.Equal(order.OrderNumber, mine.GetProperty("orders")[0].GetProperty("orderNumber").GetString());
        Assert.False(mine.GetProperty("products")[0].TryGetProperty("stockQuantity", out _));
        Assert.DoesNotContain("reorderLevel", await customer.GetStringAsync("/api/products"));
        Assert.DoesNotContain("stockQuantity", await customer.GetStringAsync("/api/products/1"));
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/products/summary")).StatusCode);
        var pending = await Create(0);
        Assert.Equal(1, (await customer.GetFromJsonAsync<JsonElement>(dashboard)).GetProperty("pending").GetInt32());
        Assert.Equal(25m, pending.Amount);
        const string notifications = "/api/admin/notifications";
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(notifications)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PostAsync("/api/admin/notification-hub/negotiate?negotiateVersion=1", null)).StatusCode);
        var feed = await admin.GetFromJsonAsync<JsonElement>(notifications);
        Assert.Equal(1, feed.GetProperty("pending").GetInt32());
        Assert.Equal(1, feed.GetProperty("unread").GetInt32());
        Assert.Equal(25m, feed.GetProperty("items")[0].GetProperty("amount").GetDecimal());
        var mark = $"{notifications}/{pending.Id}/read";
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PutAsync(mark, null)).StatusCode);
        (await admin.PutAsync(mark, null)).EnsureSuccessStatusCode();
        (await admin.PutAsync(mark, null)).EnsureSuccessStatusCode();
        feed = await admin.GetFromJsonAsync<JsonElement>(notifications);
        Assert.Equal(0, feed.GetProperty("unread").GetInt32());
        Assert.Equal(1, feed.GetProperty("pending").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await Submit(customer, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Submit(customer, 1)).StatusCode);
        Assert.Equal(1, (await Mine()).Items.Single().Available);
        var url = $"{queue}/{pending.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.PutAsJsonAsync(url, new { version = 1, status = "Approved" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(url + "/cancel", new { version = 1 })).StatusCode);
        (await customer.PostAsJsonAsync(url + "/cancel", new { version = 1 })).EnsureSuccessStatusCode();
        Assert.Equal(3, (await Mine()).Items.Single().Available);
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>(notifications)).GetProperty("pending").GetInt32());
        var reject = await Create(2);
        (await admin.PutAsJsonAsync($"{queue}/{reject.Id}", new { version = 3, status = "Rejected", reason = "Outside policy" })).EnsureSuccessStatusCode();
        Assert.Equal("Outside policy", (await Mine()).Requests.First().RejectionReason);
        var active = await Create(4);
        var day = active.CreatedUtc.ToString("yyyy-MM-dd");
        var historyUrl = $"{queue}/mine?pageSize=1&from={day}&to={day}";
        var second = await customer.GetFromJsonAsync<PagedResult<RequestDto>>(historyUrl + "&direction=asc&page=2");
        Assert.Equal(3, second!.TotalCount);
        Assert.Equal(reject.Id, Assert.Single(second.Items).Id);
        Assert.Equal(active.Id, Assert.Single((await customer.GetFromJsonAsync<PagedResult<RequestDto>>(historyUrl))!.Items).Id);
        Assert.Empty((await other.GetFromJsonAsync<PagedResult<RequestDto>>(historyUrl))!.Items);
        Assert.Single((await customer.GetFromJsonAsync<PagedResult<RequestDto>>(historyUrl + "&status=Cancelled"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.GetAsync(queue + "/mine?pageSize=101")).StatusCode);
        var eligible = "/api/orders/mine?eligible=true&status=Shipped";
        Assert.Single((await customer.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(eligible))!.Items);
        Assert.Empty((await other.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(eligible))!.Items);
        url = $"{queue}/{active.Id}";
        var focused = await admin.GetFromJsonAsync<PagedResult<RequestDto>>(queue + "?requestId=" + pending.Id);
        Assert.Equal(pending.Id, Assert.Single(focused!.Items).Id);
        var sale = Assert.Single((await admin.GetFromJsonAsync<PagedResult<ReturnSale>>("/api/returns"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/returns/{sale.Id}",
            new { version = 5, reason = "Direct", items = new[] { new ReturnItem(line, 2) } })).StatusCode);
        Assert.Single((await admin.GetFromJsonAsync<PagedResult<RequestDto>>(queue + "?status=Pending"))!.Items);
        (await admin.PutAsJsonAsync(url, new { version = 5, status = "Approved" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, new { version = 6, status = "Refunded" })).StatusCode);
        Task<HttpResponseMessage> Inspect(int arrived, int good) => admin.PutAsJsonAsync(url, new
        {
            version = 6, status = "Received",
            inspection = new Dictionary<int,object> { [line] = new { received = arrived, resellable = good } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await Inspect(0, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Inspect(3, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Inspect(1, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Inspect(1, -1)).StatusCode);
        (await Inspect(received, resellable)).EnsureSuccessStatusCode();
        Assert.Equal(3 - received, (await Mine()).Items.Single().Available);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        async Task<int> Stock() => await db.Products.Where(p => p.Id == 1).Select(p => p.StockQuantity).SingleAsync();
        Assert.Equal(21, await Stock());
        var refund = new { version = 7, status = "Refunded" };
        (await admin.PutAsJsonAsync(url, refund)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(url, refund)).StatusCode);
        Assert.Equal(21 + resellable, await Stock());
        var date = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var pnl = await admin.GetFromJsonAsync<StockPilot.Application.Finance.ProfitReport>(
            $"/api/analytics/profit?from={date}&to={date}");
        Assert.Equal((received - resellable) * 5m, pnl!.Totals.DamageLoss);
        Assert.Equal((3 - received) * 5m, pnl.Totals.Cogs);
        var history = (await Mine()).Requests.First();
        Assert.Equal("Refunded", history.Status);
        Assert.NotNull(history.ReceiptId);
        Assert.Equal(received * 12.50m, history.Amount);
        Assert.Equal(received, history.Items.Single().Received);
        Assert.Equal(2, history.Items.Single().Quantity);
        Assert.Equal(received * 12.50m, (await admin.GetFromJsonAsync<PagedResult<ReturnSale>>("/api/returns"))!.Items.Single().Returns.Single().Amount);
        Assert.Equal(3 - received, (await Mine()).Items.Single().Available);
        notices = await customer.GetFromJsonAsync<JsonElement>(inbox);
        var latest = notices.GetProperty("items")[0];
        Assert.Equal("Return refunded", latest.GetProperty("title").GetString());
        Assert.Contains($"{received * 12.50m:F2}", latest.GetProperty("detail").GetString());
        Assert.True(notices.GetProperty("hasMore").GetBoolean());
        Assert.True(await db.EmailOutbox.AnyAsync(e => e.Subject.Contains("Refunded")));
    }
}
