using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StockPilot.Tests.Api;

public class ProfileApiTests
{
    const string Root = "/api/customer/profile";
    const string Addresses = Root + "/addresses";
    internal static async Task<HttpClient> Buyer(StockPilotApiFactory factory, string email)
    {
        var client = factory.CreateClient();
        var credentials = new { email, password = "Customer123" };
        (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
        var token = await AuthorizationApiTests.ConfirmEmailAsync(factory, email);
        (await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, token })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/login", credentials)).EnsureSuccessStatusCode();
        return client;
    }

    [Fact]
    public async Task AddressesArePrivateAndDefaultFallsBackAfterRemoval()
    {
        using var factory = new StockPilotApiFactory();
        using var other = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync(Root)).StatusCode);
        using var buyer = await Buyer(factory, "first@example.test");
        (await buyer.PutAsJsonAsync(Root, new { fullName = "Casey Jones", phone = "+47 12345678" })).EnsureSuccessStatusCode();
        var contact = await buyer.GetFromJsonAsync<JsonElement>(Root);
        Assert.Equal("Casey Jones", contact.GetProperty("fullName").GetString());
        Assert.True(contact.GetProperty("registeredUtc").TryGetDateTime(out _));
        var home = new { label = "Home", recipientName = "Casey Jones", addressLine = "12 South Road", city = "Oslo", postalCode = "0123", makeDefault = false };
        (await buyer.PostAsJsonAsync(Addresses, home)).EnsureSuccessStatusCode();
        (await buyer.PostAsJsonAsync(Addresses, home with { label = "Work" })).EnsureSuccessStatusCode();
        var rows = (await buyer.GetFromJsonAsync<JsonElement>(Root)).GetProperty("addresses");
        Assert.True(rows[0].GetProperty("isDefault").GetBoolean());
        var path = Addresses + "/" + rows[1].GetProperty("id").GetString();
        using var second = await Buyer(factory, "second@example.test");
        Assert.Equal(HttpStatusCode.NotFound, (await second.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PutAsJsonAsync(path, home)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PutAsync(path + "/default", null)).StatusCode);
        (await buyer.PutAsync(path + "/default", null)).EnsureSuccessStatusCode();
        Assert.Equal("Work", (await buyer.GetFromJsonAsync<JsonElement>(Root)).GetProperty("addresses")[0].GetProperty("label").GetString());
        (await buyer.DeleteAsync(path)).EnsureSuccessStatusCode();
        Assert.True((await buyer.GetFromJsonAsync<JsonElement>(Root)).GetProperty("addresses")[0].GetProperty("isDefault").GetBoolean());
    }

    [Fact]
    public async Task PasswordRequiresCurrentSecretAndPreservesSession()
    {
        using var factory = new StockPilotApiFactory();
        const string email = "change@example.test";
        using var buyer = await Buyer(factory, email);
        const string newPassword = "AnotherSecret123";
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync(Root + "/password", new { currentPassword = "incorrect", newPassword })).StatusCode);
        (await buyer.PostAsJsonAsync(Root + "/password", new { currentPassword = "Customer123", newPassword })).EnsureSuccessStatusCode();
        (await buyer.GetAsync(Root)).EnsureSuccessStatusCode();
        using var fresh = factory.CreateClient();
        Assert.False((await fresh.PostAsJsonAsync("/api/auth/login", new { email, password = "Customer123" })).IsSuccessStatusCode);
        (await fresh.PostAsJsonAsync("/api/auth/login", new { email, password = newPassword })).EnsureSuccessStatusCode();
    }
}
