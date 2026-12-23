using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using OtpNet;

namespace StockPilot.Tests.Api;

public class TwoFactorApiTests
{
    private const string Root = "/api/auth/two-factor";
    private const string Login = "/api/auth/login";
    private const string Password = "AdminPassword123";
    private static readonly object Credentials = new { email="admin@example.test", password=Password };

    private static async Task<(Totp App,string[] Codes)> Enable(HttpClient client)
    {
        (await client.PostAsJsonAsync(Login,Credentials)).EnsureSuccessStatusCode();
        var setup = await client.PostAsJsonAsync(Root+"/setup",new {password=Password});
        setup.EnsureSuccessStatusCode();
        Assert.True(setup.Headers.CacheControl?.NoStore);
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();
        var app = new Totp(Base32Encoding.ToBytes(key!));
        var enabled = await client.PostAsJsonAsync(Root+"/enable",new {password=Password,code=app.ComputeTotp()});
        enabled.EnsureSuccessStatusCode();
        var codes = (await enabled.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codes").Deserialize<string[]>()!;
        Assert.Equal(10,codes.Distinct().Count());
        return (app,codes);
    }

    [Fact]
    public async Task SecondFactorRequiredBeforeAdminAccessAndOldCookiesRevoked()
    {
        using var factory = new StockPilotApiFactory();
        using var old = factory.CreateClient();
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await old.GetAsync(Root)).StatusCode);
        (await old.PostAsJsonAsync(Login,Credentials)).EnsureSuccessStatusCode();
        var (app,codes) = await Enable(client);
        Assert.Equal(HttpStatusCode.Unauthorized,(await old.GetAsync("/api/admin/staff")).StatusCode);
        (await client.GetAsync("/api/admin/staff")).EnsureSuccessStatusCode();
        using var fresh = factory.CreateClient();
        var login = await fresh.PostAsJsonAsync(Login,Credentials);
        Assert.Equal(HttpStatusCode.Accepted,login.StatusCode);
        Assert.True((await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("requiresTwoFactor").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized,(await fresh.GetAsync("/api/admin/staff")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await fresh.PostAsJsonAsync(Root+"/verify",new {code="invalid"})).StatusCode);
        (await fresh.PostAsJsonAsync(Root+"/verify",new {code=app.ComputeTotp()})).EnsureSuccessStatusCode();
        var log = await fresh.GetStringAsync("/api/admin/security");
        Assert.Contains("Two-factor enabled",log);
        Assert.DoesNotContain(codes[0],log);
        Assert.Equal(HttpStatusCode.BadRequest,(await fresh.PostAsJsonAsync(Root+"/disable",new {password="wrong",code=app.ComputeTotp()})).StatusCode);
        (await fresh.PostAsJsonAsync(Root+"/disable",new {password=Password,code=app.ComputeTotp()})).EnsureSuccessStatusCode();
        using var next = factory.CreateClient();
        Assert.Equal(HttpStatusCode.OK,(await next.PostAsJsonAsync(Login,Credentials)).StatusCode);
    }

    [Fact]
    public async Task ReplacingCodesRevokesOlderOnesAndEachWorksOnce()
    {
        using var factory = new StockPilotApiFactory();
        using var client = factory.CreateClient();
        var (app,codes) = await Enable(client);
        var reset = await client.PostAsJsonAsync(Root+"/regenerate",new {password=Password,code=app.ComputeTotp()});
        reset.EnsureSuccessStatusCode();
        var updated = (await reset.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codes")[0].GetString()!;
        async Task<HttpStatusCode> Recover(string code)
        {
            using var fresh = factory.CreateClient();
            Assert.Equal(HttpStatusCode.Accepted,(await fresh.PostAsJsonAsync(Login,Credentials)).StatusCode);
            return (await fresh.PostAsJsonAsync(Root+"/verify",new {code,recovery=true})).StatusCode;
        }
        Assert.Equal(HttpStatusCode.Unauthorized,await Recover(codes[0]));
        Assert.Equal(HttpStatusCode.OK,await Recover(updated));
        Assert.Equal(HttpStatusCode.Unauthorized,await Recover(updated));
        Assert.Equal(9,(await client.GetFromJsonAsync<JsonElement>(Root)).GetProperty("remaining").GetInt32());
    }
}
