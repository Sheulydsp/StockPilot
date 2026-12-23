using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Api.Controllers;
using StockPilot.Domain.Purchasing;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class PurchaseAnalyticsApiTests
{
    [Fact]
    public async Task Report_UsesOrderDateAndCurrentReceiptsIncludingRenamedSuppliers()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@example.test", password = "AdminPassword123"
        })).EnsureSuccessStatusCode();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var supplier = new Supplier("Coffee", null, null);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync();
        var day = new DateTime(2025, 5, 1, 0, 0, 0, DateTimeKind.Utc);
        PurchaseOrder Add(string name, DateTime date)
        {
            var order = new PurchaseOrder(supplier.Id, name, "admin@example.test",
                [new(1, "A", "Beans", 4, 1.25m), new(2, "B", "Tea", 1, 0.35m)]);
            db.PurchaseOrders.Add(order);
            db.Entry(order).Property(o => o.CreatedUtc).CurrentValue = date;
            return order;
        }
        Add("Old", day.AddSeconds(-1));
        var partial = Add("Old", day);
        var full = Add("Coffee", day.AddHours(23));
        Add("Coffee", day.AddDays(1));
        await db.SaveChangesAsync();
        partial.Receive(new Dictionary<int, int> { [partial.Lines.Single(l => l.Sku == "A").Id] = 2 });
        full.Receive(full.Lines.ToDictionary(l => l.Id, l => l.OrderedQuantity));
        await db.SaveChangesAsync();

        const string url = "/api/analytics/purchases";
        var response = await client.GetAsync(url + "?from=2025-05-01&to=2025-05-01");
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        var report = await response.Content.ReadFromJsonAsync<PurchaseReport>();
        Assert.Equal(2, report!.Orders.Count);
        Assert.Equal("Coffee", Assert.Single(report.Suppliers).Name);
        Assert.Equal(new PurchaseTotals(2, 1, 10, 7, 10.70m, 7.85m), report.Totals);
        Assert.Equal(2.85m, report.Totals.OutstandingValue);
        Assert.Equal(3, report.Totals.RemainingUnits);
        Assert.Equal(report.Totals, report.Suppliers[0].Totals);
        var empty = await client.GetFromJsonAsync<PurchaseReport>(url + "?from=2024-01-01&to=2024-12-31");
        Assert.Empty(empty!.Orders);
        Assert.Equal(0m, empty.Totals.OrderedValue);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "?from=2025-02-01&to=2025-01-01")).StatusCode);
    }
}
