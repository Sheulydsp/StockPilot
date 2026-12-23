using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Infrastructure.Persistence;
using StockPilot.Domain.Products;

namespace StockPilot.Tests.Api;

public class WishlistApiTests
{
    [Fact]
    public async Task PrivateWishlistNotifiesOnlyOnRestock()
    {
        const string root = "/api/customer/wishlist";
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync(root)).StatusCode);
        (await admin.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(root)).StatusCode);
        using var buyer = await ProfileApiTests.Buyer(factory, "wish@example.test");
        using var other = await ProfileApiTests.Buyer(factory, "other@example.test");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var product = new Product("WISH", "Blue cup", 12m, 0, 2);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var path = root + "/" + product.Id;
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PutAsync(root + "/-1", null)).StatusCode);
        (await buyer.PutAsync(path, null)).EnsureSuccessStatusCode();
        (await buyer.PutAsync(path, null)).EnsureSuccessStatusCode();
        (await other.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>(root))!);
        var saved = Assert.Single((await buyer.GetFromJsonAsync<JsonElement[]>(root))!);
        Assert.False(saved.GetProperty("available").GetBoolean());
        Assert.False(saved.TryGetProperty("stockQuantity", out _));
        for (var i = 0; i < 2; i++)
            (await admin.PostAsJsonAsync($"/api/products/{product.Id}/stock-adjustments", new { quantityChange = 1 })).EnsureSuccessStatusCode();
        Assert.True((await buyer.GetFromJsonAsync<JsonElement>(root))[0].GetProperty("available").GetBoolean());
        var feed = await buyer.GetFromJsonAsync<JsonElement>("/api/customer/notifications");
        Assert.Single(feed.GetProperty("items").EnumerateArray(), n => n.GetProperty("title").GetString() == "Back in stock");
        (await buyer.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.Empty((await buyer.GetFromJsonAsync<JsonElement[]>(root))!);
    }
}
