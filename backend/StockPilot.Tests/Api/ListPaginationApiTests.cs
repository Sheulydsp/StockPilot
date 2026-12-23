using StockPilot.Application.Purchasing;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Api.Controllers;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class ListPaginationApiTests
{
    [Fact]
    public async Task PurchaseOrders_CreateMultipleLinesWithoutChangingStock()
    {
        using var factory = new StockPilotApiFactory();
        using var client = await CreateAdminClientAsync(factory);
        var response = await client.PostAsJsonAsync("/api/suppliers", new { name = "West Goods" });
        var supplier = await response.Content.ReadFromJsonAsync<SupplierDto>();
        var products = (await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products"))!.Items;
        var first = new PurchaseOrderLineCommand(products[0].Id, 3, 1.25m);
        var second = new PurchaseOrderLineCommand(products[1].Id, 2, 2.10m);
        const string url = "/api/purchase-orders";
        Task<HttpResponseMessage> Place(params PurchaseOrderLineCommand[] items) =>
            client.PostAsJsonAsync(url, new CreatePurchaseOrderCommand(supplier!.Id, items));

        Assert.Equal(HttpStatusCode.BadRequest, (await Place()).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(first, first)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(first with { UnitCost = 0.001m })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Place(first with { Quantity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Place(first with { ProductId = int.MaxValue })).StatusCode);

        var created = await Place(first, second);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var order = await created.Content.ReadFromJsonAsync<PurchaseOrderDto>();
        Assert.Equal("Ordered", order!.Status);
        Assert.Equal(7.95m, order.Total);
        Assert.Equal(2, order.Items.Count);
        Assert.All(order.Items, line => Assert.Equal(0, line.ReceivedQuantity));
        var after = await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products");
        Assert.Equal(products.ToArray(), after!.Items.ToArray());
        var history = await client.GetFromJsonAsync<PagedResult<PurchaseOrderDto>>(url + "?search=west");
        Assert.Equal(order.OrderNumber, Assert.Single(history!.Items).OrderNumber);
        (await client.PutAsJsonAsync($"/api/suppliers/{supplier!.Id}/activation", new { isActive = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Place(first)).StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(1, await db.PurchaseOrders.CountAsync());
        Assert.Equal(1, await db.AuditEntries.CountAsync(x => x.EntityType == "Purchase order"));
    }

    [Fact]
    public async Task Suppliers_ValidateSearchEditAndRestoreWithAudit()
    {
        using var factory = new StockPilotApiFactory();
        using var client = await CreateAdminClientAsync(factory);
        const string url = "/api/suppliers";
        var invalid = await client.PostAsJsonAsync(url, new { name = " ", email = "bad" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var created = await client.PostAsJsonAsync(url, new { name = " North ", email = "info@north.test" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var supplier = await created.Content.ReadFromJsonAsync<SupplierDto>();
        Assert.NotNull(supplier);
        Assert.Equal("North", supplier.Name);
        var duplicate = await client.PostAsJsonAsync(url, new { name = "north" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var path = $"{url}/{supplier.Id}";
        (await client.PutAsJsonAsync(path, new { name = "Nordic", phone = "+47 12345678" })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync(path + "/activation", new { isActive = false })).EnsureSuccessStatusCode();
        var hidden = await client.GetFromJsonAsync<PagedResult<SupplierDto>>(url + "?active=true");
        Assert.Empty(hidden!.Items);
        var matches = await client.GetFromJsonAsync<PagedResult<SupplierDto>>(url + "?active=false&search=ORD");
        Assert.Equal("+47 12345678", Assert.Single(matches!.Items).Phone);
        var restored = await client.PutAsJsonAsync(path + "/activation", new { isActive = true });
        Assert.True((await restored.Content.ReadFromJsonAsync<SupplierDto>())!.IsActive);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(4, await db.AuditEntries.CountAsync(x => x.EntityType == "Supplier"));
    }

    [Fact]
    public async Task Products_ArePagedSearchableAndSortable()
    {
        using var factory = new StockPilotApiFactory();
        using var client = await CreateAdminClientAsync(factory);

        var firstPage = await client.GetFromJsonAsync<PagedResult<ProductDto>>(
            "/api/products?page=1&pageSize=2&sortBy=price&direction=desc");
        Assert.NotNull(firstPage);
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(2, firstPage.TotalPages);
        Assert.Equal("Ceramic Travel Mug", firstPage.Items[0].Name);

        var secondPage = await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products?page=2&pageSize=2");
        Assert.NotNull(secondPage);
        Assert.Single(secondPage.Items);

        var search = await client.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products?search=Earl&page=1&pageSize=10");
        Assert.NotNull(search);
        Assert.Equal(1, search.TotalCount);
        Assert.Equal("Earl Grey Tea", Assert.Single(search.Items).Name);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/products?pageSize=101")).StatusCode);
        var summary = await client.GetFromJsonAsync<InventorySummaryDto>("/api/products/summary");
        Assert.NotNull(summary);
        Assert.Equal(3, summary.ProductCount);
        Assert.Equal(45, summary.TotalUnits);
    }

    [Fact]
    public async Task CustomerDirectory_SearchReturnsOnlyMatchingPage()
    {
        using var factory = new StockPilotApiFactory();
        var email = $"paged-customer-{Guid.NewGuid():N}@example.test";
        using var customerClient = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);
        using var adminClient = await CreateAdminClientAsync(factory);

        var response = await adminClient.GetFromJsonAsync<PagedResult<AdminCustomerDto>>(
            $"/api/admin/customers?search={Uri.EscapeDataString(email)}&page=1&pageSize=1");

        Assert.NotNull(response);
        Assert.Equal(1, response.TotalCount);
        Assert.Equal(1, response.TotalPages);
        Assert.Equal(email, Assert.Single(response.Items).Email);
    }

    [Fact]
    public async Task CustomerAndAdminOrderLists_ArePagedAndSearchable()
    {
        using var factory = new StockPilotApiFactory();
        using var customerClient = factory.CreateClient();
        var email = $"paged-orders-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);
        var confirmation = await ReadEmailTokenAsync(factory, email);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/confirm-email", new { email, token = confirmation })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);
        var placed = await customerClient.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = 1, quantity = 1 } },
            recipientName = "Test Customer", addressLine = "1 Main Street", city = "Oslo", postalCode = "0001"
        });
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var order = await placed.Content.ReadFromJsonAsync<CustomerOrderDto>();
        Assert.NotNull(order);

        var mine = await customerClient.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(
            $"/api/orders/mine?page=1&pageSize=1&search={Uri.EscapeDataString(order.OrderNumber)}");
        Assert.NotNull(mine);
        Assert.Equal(1, mine.TotalCount);
        Assert.Equal(order.OrderNumber, Assert.Single(mine.Items).OrderNumber);
        var day = order.CreatedUtc.ToString("yyyy-MM-dd");
        var sameDay = $"/api/orders/mine?from={day}&to={day}&status=Placed&direction=asc";
        Assert.Single((await customerClient.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(sameDay))!.Items);
        Assert.Empty((await customerClient.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(sameDay + "&eligible=true"))!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await customerClient.GetAsync("/api/orders/mine?from=2026-02-02&to=2026-02-01")).StatusCode);

        using var adminClient = await CreateAdminClientAsync(factory);
        var allOrders = await adminClient.GetFromJsonAsync<PagedResult<CustomerOrderDto>>(
            $"/api/orders?page=1&pageSize=1&search={Uri.EscapeDataString(email)}");
        Assert.NotNull(allOrders);
        Assert.Equal(1, allOrders.TotalCount);
        Assert.Equal(email, Assert.Single(allOrders.Items).CustomerEmail);
    }

    [Fact]
    public async Task AdminPointOfSale_RecordsStockChangeAndAuditEvent()
    {
        using var factory = new StockPilotApiFactory();
        using var client = await CreateAdminClientAsync(factory);

        var response = await client.PostAsJsonAsync("/api/sales", new
        {
            items = new[] { new { productId = 1, quantity = 2 } }
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var receipt = await response.Content.ReadFromJsonAsync<SaleReceiptDto>();
        Assert.NotNull(receipt);
        Assert.Equal(25m, receipt.Total);

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(22, (await database.Products.SingleAsync(product => product.Id == 1)).StockQuantity);
        var audit = await database.AuditEntries.SingleAsync(entry => entry.Action == "Point-of-sale sale");
        Assert.Equal("24", audit.OldValue);
        Assert.Equal("22", audit.NewValue);
        Assert.Equal("admin@example.test", audit.ActorEmail);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = 1, quantity = 1 } }, recipientName = "Admin",
            addressLine = "1 Main Street", city = "Oslo", postalCode = "0001"
        })).StatusCode);
    }

    [Fact]
    public async Task AdminCancellation_RestoresStockOnceAndAuditsTheRestock()
    {
        using var factory = new StockPilotApiFactory();
        using var customerClient = factory.CreateClient();
        var email = $"cancel-order-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);
        var token = await ReadEmailTokenAsync(factory, email);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);
        var orderResponse = await customerClient.PostAsJsonAsync("/api/orders", new
        {
            items = new[] { new { productId = 1, quantity = 2 } }, recipientName = "Test Customer",
            addressLine = "1 Main Street", city = "Oslo", postalCode = "0001"
        });
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<CustomerOrderDto>();
        Assert.NotNull(order);

        using var adminClient = await CreateAdminClientAsync(factory);
        var cancellationResponses = await Task.WhenAll(
            adminClient.PutAsJsonAsync($"/api/orders/{order.Id}/status", new { status = "Cancelled" }),
            adminClient.PutAsJsonAsync($"/api/orders/{order.Id}/status", new { status = "Cancelled" }));
        Assert.Single(cancellationResponses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(cancellationResponses, response => response.StatusCode == HttpStatusCode.Conflict);

        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Equal(24, (await database.Products.SingleAsync(product => product.Id == 1)).StockQuantity);
        var restockAudit = await database.AuditEntries.SingleAsync(entry => entry.Action == "Order cancellation restock");
        Assert.Equal("22", restockAudit.OldValue);
        Assert.Equal("24", restockAudit.NewValue);
        Assert.Equal("admin@example.test", restockAudit.ActorEmail);
        Assert.Equal(1, await database.EmailOutbox.CountAsync(message => message.Recipient == email
            && message.Subject.Contains("update") && message.Body.Contains("Cancelled")));
    }

    [Fact]
    public async Task AdminCanEditAndDeactivateProduct_CustomersOnlySeeActiveProducts()
    {
        using var factory = new StockPilotApiFactory();
        using var adminClient = await CreateAdminClientAsync(factory);

        var update = await adminClient.PutAsJsonAsync("/api/products/1", new
        {
            sku = "COF-002", name = "House Blend Reserve", description = "Updated roast details",
            unitPrice = 14.25m, reorderLevel = 7
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var updated = await update.Content.ReadFromJsonAsync<ProductDto>();
        Assert.NotNull(updated);
        Assert.Equal(24, updated.StockQuantity);
        Assert.Equal("COF-002", updated.Sku);

        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PutAsJsonAsync("/api/products/1", new
        {
            sku = "TEA-014", name = "Duplicate SKU", description = (string?)null,
            unitPrice = 10m, reorderLevel = 1
        })).StatusCode);

        var deactivated = await adminClient.PutAsJsonAsync("/api/products/1/activation", new { isActive = false });
        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.False((await deactivated.Content.ReadFromJsonAsync<ProductDto>())!.IsActive);
        Assert.Equal(2, (await adminClient.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products"))!.TotalCount);
        Assert.Equal(3, (await adminClient.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products?includeInactive=true"))!.TotalCount);

        using var customerClient = factory.CreateClient();
        var email = $"active-catalog-{Guid.NewGuid():N}@example.test";
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/register", new { email, password = "Customer123" })).StatusCode);
        var token = await ReadEmailTokenAsync(factory, email);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await customerClient.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).StatusCode);
        var customerCatalog = await customerClient.GetFromJsonAsync<PagedResult<ProductDto>>("/api/products");
        Assert.NotNull(customerCatalog);
        Assert.Equal(2, customerCatalog.TotalCount);
        Assert.Equal(HttpStatusCode.NotFound, (await customerClient.GetAsync("/api/products/1")).StatusCode);

        Assert.Equal(HttpStatusCode.OK,
            (await adminClient.PutAsJsonAsync("/api/products/1/activation", new { isActive = true })).StatusCode);
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        Assert.Contains(await database.AuditEntries.Where(entry => entry.EntityId == 1).Select(entry => entry.Action).ToListAsync(),
            action => action == "Product updated");
        Assert.Contains(await database.AuditEntries.Where(entry => entry.EntityId == 1).Select(entry => entry.Action).ToListAsync(),
            action => action == "Product deactivated");
        Assert.Contains(await database.AuditEntries.Where(entry => entry.EntityId == 1).Select(entry => entry.Action).ToListAsync(),
            action => action == "Product activated");
    }

    private static async Task<HttpClient> CreateAdminClientAsync(StockPilotApiFactory factory)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = "admin@example.test",
            password = "AdminPassword123"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    private static async Task<string> ReadEmailTokenAsync(StockPilotApiFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var body = await database.EmailOutbox.Where(message => message.Recipient == email && message.Subject == "Confirm your StockPilot account")
            .Select(message => message.Body).FirstAsync();
        var link = body.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
        var uri = new Uri(link);
        foreach (var part in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (Uri.UnescapeDataString(pair[0]) == "token") return Uri.UnescapeDataString(pair[1]);
        }
        throw new InvalidOperationException("The confirmation link did not contain a token.");
    }
}
