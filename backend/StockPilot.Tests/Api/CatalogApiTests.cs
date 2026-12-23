using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;
using StockPilot.Application.Common;
using StockPilot.Application.Products;

namespace StockPilot.Tests.Api;

public sealed class CatalogApiTests
{
    [Fact]
    public async Task PhotosAndCategoriesRespectVisibilityAndPriceFilters()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        using var buyer = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        var email = "catalog@example.test";
        var credentials = new { email, password = "Customer123" };
        (await buyer.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var token = await AuthorizationApiTests.ConfirmEmailAsync(factory, email);
        (await buyer.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).EnsureSuccessStatusCode();
        (await buyer.PostAsJsonAsync("/api/auth/login", credentials)).EnsureSuccessStatusCode();
        const string cats = "/api/categories";
        var name = new { name = "Tableware" };
        Assert.Equal(HttpStatusCode.Forbidden, (await buyer.PostAsJsonAsync(cats, name)).StatusCode);
        var category = await admin.PostAsJsonAsync(cats, name);
        var id = (await category.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(cats, new { name = " tableware " })).StatusCode);
        object Body(byte[]? photo, bool removePhoto = false) => new {
            sku = "CUP-9", name = "Cup", unitPrice = 7.95m, initialStock = 2, reorderLevel = 1,
            catalog = new { categoryId = id, photo, removePhoto }
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/products", Body([1,2,3]))).StatusCode);
        using var bitmap = new SKBitmap(1100, 550);
        bitmap.Erase(SKColors.Green);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var created = await admin.PostAsJsonAsync("/api/products", Body(png.ToArray()));
        created.EnsureSuccessStatusCode();
        var item = (await created.Content.ReadFromJsonAsync<ProductDto>())!;
        var path = $"/api/products/{item.Id}";
        var url = $"{path}/photo/{item.PhotoVersion}";
        var photo = await buyer.GetAsync(url);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType?.MediaType);
        using var scaled = SKBitmap.Decode(await photo.Content.ReadAsByteArrayAsync());
        Assert.Equal(960, scaled.Width);
        Assert.Equal(480, scaled.Height);
        var search = $"/api/products?categoryId={id}&minPrice=7.95&maxPrice=7.95";
        var list = await buyer.GetFromJsonAsync<PagedResult<ProductDto>>(search);
        Assert.Equal("Tableware", Assert.Single(list!.Items).CategoryName);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.GetAsync("/api/products?minPrice=10&maxPrice=9")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"{cats}/{id}")).StatusCode);
        (await admin.PutAsJsonAsync($"{cats}/{id}", new { name = "Cups" })).EnsureSuccessStatusCode();
        var replaced = await admin.PutAsJsonAsync(path, Body(png.ToArray()));
        replaced.EnsureSuccessStatusCode();
        var change = (await replaced.Content.ReadFromJsonAsync<ProductDto>())!;
        Assert.Equal("Cups", change.CategoryName);
        Assert.NotEqual(item.PhotoVersion, change.PhotoVersion);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(url)).StatusCode);
        (await admin.PutAsJsonAsync(path + "/activation", new { isActive = false })).EnsureSuccessStatusCode();
        url = $"{path}/photo/{change.PhotoVersion}";
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.GetAsync(url)).StatusCode);
        (await admin.GetAsync(url)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync(path, Body(null, true))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(url)).StatusCode);
        (await admin.PutAsJsonAsync(path, new { sku = "CUP-9", name = "Cup", unitPrice = 7.95m, reorderLevel = 1, catalog = new {} })).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"{cats}/{id}")).EnsureSuccessStatusCode();
    }
}
