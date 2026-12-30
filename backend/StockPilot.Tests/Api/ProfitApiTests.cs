using System.Net;
using System.Net.Http.Json;
using StockPilot.Application.Finance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class ProfitApiTests
{
    [Fact]
    public async Task CostSnapshots_ExpensesAndCorrectionsAreIndependent()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        (await client.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        const string url = "/api/analytics/profit";
        var day = DateOnly.FromDateTime(DateTime.UtcNow);
        async Task<ProfitReport> Get() => (await client.GetFromJsonAsync<ProfitReport>($"{url}?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}"))!;
        async Task Sell() => (await client.PostAsJsonAsync("/api/sales", new { items = new[] { new { productId = 1, quantity = 2 } } })).EnsureSuccessStatusCode();
        await Sell();
        var overview = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/analytics/overview?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");
        Assert.Equal(1, overview.GetProperty("orders").GetInt32());
        Assert.Equal(0, overview.GetProperty("previousOrders").GetInt32());
        Assert.Equal(25m, overview.GetProperty("totals").GetProperty("revenue").GetDecimal());
        Assert.Equal(2, overview.GetProperty("best")[0].GetProperty("units").GetInt32());
        Assert.Equal("Walk-in", overview.GetProperty("statuses")[0].GetProperty("label").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, overview.GetProperty("trend")[0].GetProperty("totals").GetProperty("netProfit").ValueKind);
        var missing = await Get();
        Assert.Equal(1, missing.Totals.MissingCosts);
        Assert.Null(missing.Totals.NetProfit);
        Assert.Equal(25m, missing.Totals.Revenue);
        var lineUrl = $"{url}/costs/lines/{missing.Lines.Single().Id}";
        (await client.PutAsJsonAsync(lineUrl, new { unitCost = 5m })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(lineUrl, new { unitCost = 4m })).StatusCode);
        (await client.PutAsJsonAsync(url + "/costs/products/1", new { unitCost = 8m })).EnsureSuccessStatusCode();
        await Sell();
        (await client.PutAsJsonAsync(url + "/costs/products/1", new { unitCost = 9m, previousCost = 8m })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(url + "/expenses", new { date = day, description = "Rent", amount = 30m })).EnsureSuccessStatusCode();
        var report = await Get();
        Assert.Equal(26m, report.Totals.Cogs);
        Assert.Equal(24m, report.Totals.GrossProfit);
        Assert.Equal(-6m, report.Totals.NetProfit);
        Assert.Equal(-12m, report.Totals.NetMargin);
        Assert.Equal(48m, report.Totals.GrossMargin);
        Assert.Equal(report.Totals, report.Months.Single().Totals);
        (await client.PostAsync($"{url}/expenses/{report.Expenses.Single().Id}/void", null)).EnsureSuccessStatusCode();
        Assert.Equal(24m, (await Get()).Totals.NetProfit);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url + "?from=2026-02-02&to=2026-02-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(url + "/expenses",
            new { date = day, description = "Test", amount = -1m })).StatusCode);
    }

    [Fact]
    public void MonthlyResults_ZeroRevenueAndDamagedRefunds()
    {
        var start = new DateOnly(2026, 1, 1);
        var report = ProfitReport.Build(start, start.AddMonths(2),
            [new(1, start, "A", "ABC", "Tea", 3, 2, 1, 10m, 4m),
             new(2, start.AddMonths(2), "B", "DEF", "Coffee", 1, 1, 0, 12m, null)],
            [new(1, start.AddMonths(1), "Rent", 7m)], []);
        Assert.Equal(3, report.Months.Count);
        Assert.Equal(4m, report.Totals.Cogs);
        Assert.Equal(4m, report.Totals.DamageLoss);
        Assert.Equal(2m, report.Months[0].Totals.NetProfit);
        Assert.Null(report.Months[1].Totals.NetMargin);
        Assert.Equal(0m, report.Months[2].Totals.NetProfit);
        Assert.Equal(-5m, report.Totals.NetProfit);
    }

    [Fact]
    public async Task VoidExpense_RepeatedRequests_DoNotDuplicateAuditEntries()
    {
        // Arrange
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new
            {
                email = "admin@example.test",
                password = "AdminPassword123"
            });

        login.EnsureSuccessStatusCode();

        const string url = "/api/analytics/profit";

        var day = DateOnly.FromDateTime(DateTime.UtcNow);

        var description = $"Electricity-{Guid.NewGuid():N}";

        var createResponse = await client.PostAsJsonAsync(
            $"{url}/expenses",
            new
            {
                date = day,
                description,
                amount = 500m
            });

        createResponse.EnsureSuccessStatusCode();

        var report = await client.GetFromJsonAsync<ProfitReport>(
            $"{url}?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");

        var expense = Assert.Single(
    report!.Expenses,
    e => e.Description == description);

        // Act
        var firstResponse = await client.PostAsync(
            $"{url}/expenses/{expense.Id}/void",
            null);

        var secondResponse = await client.PostAsync(
            $"{url}/expenses/{expense.Id}/void",
            null);

        // Assert HTTP responses
        Assert.Equal(
            HttpStatusCode.NoContent,
            firstResponse.StatusCode);

        Assert.Equal(
            HttpStatusCode.NoContent,
            secondResponse.StatusCode);

        // Verify the database state
        using var scope = factory.Services.CreateScope();

        var db = scope.ServiceProvider
            .GetRequiredService<InventoryDbContext>();

        var savedExpense = await db.OperatingExpenses
            .AsNoTracking()
            .SingleAsync(e => e.Id == expense.Id);

        Assert.True(savedExpense.Voided);

        // Verify that only one void audit entry exists
        var auditCount = await db.AuditEntries
            .CountAsync(a =>
                a.EntityType == "Expense" &&
                a.EntityId == expense.Id &&
                a.Action == "Expense voided");

        Assert.Equal(1, auditCount);

        // Verify that the expense is excluded from reporting
        var updatedReport = await client.GetFromJsonAsync<ProfitReport>(
            $"{url}?from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}");

        Assert.DoesNotContain(
            updatedReport!.Expenses,
            e => e.Id == expense.Id);
    }
}
