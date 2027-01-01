using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StockPilot.Tests.Api;

public class ShippingSettingsTests
{
    private const string Path = "/api/shipping";

    private static async Task<HttpClient> Admin(StockPilotApiFactory factory)
    {
        var client = factory.CreateClient();
        using var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "admin@example.test", password = "AdminPassword123" });
        login.EnsureSuccessStatusCode();
        return client;
    }

    [Fact]
    public async Task CustomerCanReadSavedRatesIncludingDisabledOptions()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = await Admin(factory);
        using var buyer = await ProfileApiTests.Buyer(factory, "rates@example.test");
        using var save = await admin.PutAsJsonAsync(Path,
            new { standard = 999999m, express = (decimal?)null, freeFrom = (decimal?)null });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        using var response = await buyer.GetAsync(Path);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl?.NoStore);
        var rates = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, rates.GetProperty("id").GetInt32());
        Assert.Equal(999999m, rates.GetProperty("standard").GetDecimal());
        Assert.Equal(JsonValueKind.Null, rates.GetProperty("express").ValueKind);
        Assert.Equal(JsonValueKind.Null, rates.GetProperty("freeFrom").ValueKind);
    }

    [Theory]
    [InlineData("standard", "1000000")]
    [InlineData("express", "-0.01")]
    [InlineData("freeFrom", "10.001")]
    public async Task InvalidUpdatePreservesAllSavedRates(string field, string value)
    {
        using var factory = new StockPilotApiFactory();
        using var admin = await Admin(factory);
        var rates = new Dictionary<string, decimal>
        { ["standard"] = 0m, ["express"] = 9.50m, ["freeFrom"] = 25m };
        using var save = await admin.PutAsJsonAsync(Path, rates);
        save.EnsureSuccessStatusCode();

        rates["standard"] = 5m;
        rates[field] = decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
        using var rejected = await admin.PutAsJsonAsync(Path, rates);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var saved = await admin.GetFromJsonAsync<JsonElement>(Path);
        Assert.Equal(0m, saved.GetProperty("standard").GetDecimal());
        Assert.Equal(9.50m, saved.GetProperty("express").GetDecimal());
        Assert.Equal(25m, saved.GetProperty("freeFrom").GetDecimal());
    }
}
