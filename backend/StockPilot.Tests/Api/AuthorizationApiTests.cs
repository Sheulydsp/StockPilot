using Npgsql;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class AuthorizationApiTests
{
    [Fact]
    public async Task ProtectedEndpoints_RejectAnonymousRequests()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/suppliers")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/purchase-orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/analytics/purchases")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/analytics/profit")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/analytics/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/analytics/profit/expenses", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/returns")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/returns/1", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/purchase-orders", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/purchase-orders/1/receipts", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/analytics")).StatusCode);
    }

    [Fact]
    public async Task Customer_CanBrowseButCannotUseAdminEndpoints()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var email = $"customer-{Guid.NewGuid():N}@example.test";
        var register = await client.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" });
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/products")).StatusCode);
        var confirmation = await ConfirmEmailAsync(factory, email);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token = confirmation })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/stock-alerts")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/suppliers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/purchase-orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/analytics/purchases")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/analytics/profit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/analytics/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/analytics/profit/expenses", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/returns")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/returns/1", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/purchase-orders", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/purchase-orders/1/receipts", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/customers")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/sales", new { items = new[] { new { productId = 1, quantity = 1 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/products/1", new
        {
            sku = "TRY-001",
            name = "Unauthorized edit",
            description = "",
            unitPrice = 1m,
            reorderLevel = 0
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/products/1/activation", new { isActive = false })).StatusCode);
    }

    [Fact]
    public async Task Admin_CanReadAnalyticsAndCustomerDirectory()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@example.test",
            password = "AdminPassword123"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/analytics")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/customers")).StatusCode);
    }

    internal static async Task<string> ConfirmEmailAsync(StockPilotApiFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var body = await database.EmailOutbox.Where(message => message.Recipient == email)
            .OrderByDescending(message => message.Id).Select(message => message.Body).FirstAsync();
        var link = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
        return GetQueryValue(new Uri(link), "token");
    }

    private static string GetQueryValue(Uri uri, string key)
    {
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (Uri.UnescapeDataString(pair[0]) == key) return Uri.UnescapeDataString(pair[1]);
        }
        throw new InvalidOperationException($"The link did not contain {key}.");
    }
}

public sealed class StockPilotApiFactory : WebApplicationFactory<Program>
{
    public StockPilot.Application.Sales.ISalesService?
        SalesService
    { get; init; }
    public StockPilot.Api.Services.ITestGateway?
    Gateway
    { get; init; }
    private readonly string _databaseDirectory = Directory.CreateTempSubdirectory("stockpilot-api-tests-").FullName;

    private readonly string? _postgres = Environment.GetEnvironmentVariable("STOCKPILOT_TEST_POSTGRES");
    private string? _createdDatabase;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        if (SalesService is { } sales)
        {
            builder.ConfigureServices(services =>
                services.AddScoped(_ => sales));
        }
        if (Gateway != null) builder.ConfigureServices(services => services.AddSingleton(Gateway));
        if (!string.IsNullOrWhiteSpace(_postgres))
        {
            var name = "stockpilot_test_" + Guid.NewGuid().ToString("N");
            using var admin = new NpgsqlConnection(_postgres);
            admin.Open();
            using var create = new NpgsqlCommand($"CREATE DATABASE {name}", admin);
            create.ExecuteNonQuery();
            _createdDatabase = name;
            var test = new NpgsqlConnectionStringBuilder(_postgres) { Database = name, Pooling = false };
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IDbContextOptionsConfiguration<InventoryDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
                services.AddDbContext<InventoryDbContext>(o => o.UseNpgsql(test.ConnectionString,
                    pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "inventory")));
                services.AddDbContext<AuthDbContext>(o => o.UseNpgsql(test.ConnectionString,
                    pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "auth")));
            });
        }
        else
        {
            ConfigureSqlite(builder);
        }
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Stripe:SecretKey"] = "",
                ["Stripe:WebhookSecret"] = Gateway == null ? "" : "whsec_fixture",
                ["BootstrapAdmin:Email"] = "admin@example.test",
                ["BootstrapAdmin:Password"] = "AdminPassword123"
            }));
    }

    private void ConfigureSqlite(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDbContextOptionsConfiguration<InventoryDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
            services.AddDbContext<InventoryDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(_databaseDirectory, "inventory.db")}"));
            services.AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(_databaseDirectory, "auth.db")}"));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && _createdDatabase is { } name)
        {
            using var admin = new NpgsqlConnection(_postgres);
            admin.Open();
            using var drop = new NpgsqlCommand($"DROP DATABASE {name}", admin);
            drop.ExecuteNonQuery();
            _createdDatabase = null;
        }
        if (disposing && Directory.Exists(_databaseDirectory)) Directory.Delete(_databaseDirectory, recursive: true);
    }
}
