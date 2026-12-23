using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace StockPilot.Tests.Api;

public class StaffApiTests
{
    [Fact]
    public async Task AccessIsEnforcedAndOldSessionsLosePrivileges()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        const string path = "/api/admin/staff";
        Assert.Equal(HttpStatusCode.Unauthorized,(await admin.GetAsync(path)).StatusCode);
        (await admin.PostAsJsonAsync("/api/auth/login", new {email="admin@example.test",password="AdminPassword123"})).EnsureSuccessStatusCode();
        using var customer = await ProfileApiTests.Buyer(factory,"buyer@example.test");
        Assert.Equal(HttpStatusCode.Forbidden,(await customer.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PostAsJsonAsync(path,new {email="buyer@example.test",role="Manager"})).StatusCode);
        const string email = "staff@example.test";
        var account = new {email, role="Manager"};
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PostAsJsonAsync(path,account with {role="Admin"})).StatusCode);
        (await admin.PostAsJsonAsync(path,account)).EnsureSuccessStatusCode();
        var row = Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>(path))!);
        var update = path + "/" + row.GetProperty("id").GetString();
        var token = await AuthorizationApiTests.ConfirmEmailAsync(factory,email);
        const string password = "ExamplePassword123";
        using var staff = factory.CreateClient();
        (await staff.PostAsJsonAsync("/api/auth/reset-password",new {email,token,newPassword=password})).EnsureSuccessStatusCode();
        Task<HttpResponseMessage> Login() => staff.PostAsJsonAsync("/api/auth/login",new {email,password});
        (await Login()).EnsureSuccessStatusCode();
        (await staff.GetAsync("/api/analytics")).EnsureSuccessStatusCode();
        (await staff.GetAsync("/api/analytics/profit?from=2026-01-01&to=2026-01-30")).EnsureSuccessStatusCode();
        (await staff.GetAsync("/api/admin/audit/history")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.GetAsync("/api/admin/security")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PutAsJsonAsync("/api/shipping",new {standard=4})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PutAsJsonAsync("/api/analytics/profit/costs/products/1",new {unitCost=4})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PostAsJsonAsync("/api/analytics/profit/expenses",new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PostAsync("/api/analytics/profit/expenses/1/void",null)).StatusCode);
        (await staff.GetAsync("/api/return-requests")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PostAsJsonAsync(path,account)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PutAsJsonAsync(update,new {role="Admin",enabled=true})).StatusCode);
        var access = new {role="WarehouseStaff",enabled=true};
        (await admin.PutAsJsonAsync(update,access)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,(await staff.GetAsync("/api/analytics")).StatusCode);
        (await Login()).EnsureSuccessStatusCode();
        foreach(var endpoint in new[]{"products/summary","admin/stock-alerts","purchase-orders","orders","suppliers","shipping"})
            (await staff.GetAsync("/api/"+endpoint)).EnsureSuccessStatusCode();
        foreach(var endpoint in new[]{"analytics","admin/staff","coupons","admin/notifications","return-requests","returns","admin/customers","customer/profile"})
            Assert.Equal(HttpStatusCode.Forbidden,(await staff.GetAsync("/api/"+endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PutAsJsonAsync("/api/orders/1/status",new {status="Cancelled"})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await staff.PostAsJsonAsync("/api/sales",new {})).StatusCode);
        (await admin.PutAsJsonAsync(update,access with {enabled=false})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,(await staff.GetAsync("/api/products/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await Login()).StatusCode);
        var log = await admin.GetStringAsync("/api/admin/security?pageSize=50");
        foreach (var action in new[] {"Signed in","Sign-in failed","Staff invited","Role changed","Staff disabled"})
            Assert.Contains(action,log);
        Assert.DoesNotContain(password,log);
        Assert.DoesNotContain(token,log);
        Assert.DoesNotContain("Role changed",await admin.GetStringAsync("/api/admin/audit/history"));
    }
}
