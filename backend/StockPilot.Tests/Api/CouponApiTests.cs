using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;

namespace StockPilot.Tests.Api;

public class CouponApiTests
{
    [Fact]
    public async Task PreviewDoesNotSpendCodeAndOrderRechecksRules()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new { email="admin@example.test",password="AdminPassword123" })).EnsureSuccessStatusCode();
        using var buyer = await ProfileApiTests.Buyer(factory,"deal@example.test");
        const string path = "/api/coupons";
        var deal = new { code="Deal", percentage=false, value=1m, minimum=20, usageLimit=1 };
        Assert.Equal(HttpStatusCode.Forbidden,(await buyer.PostAsJsonAsync(path,deal)).StatusCode);
        (await admin.PostAsJsonAsync(path,deal)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict,(await admin.PostAsJsonAsync(path,deal)).StatusCode);
        var items = new[] { new {productId=1,quantity=3} };
        Task<HttpResponseMessage> Quote(int quantity) => buyer.PostAsJsonAsync(path+"/preview",new {code="deal",items=new[]{new {productId=1,quantity}}});
        Assert.Equal(HttpStatusCode.BadRequest,(await Quote(1)).StatusCode);
        var quote = await Quote(3);
        quote.EnsureSuccessStatusCode();
        Assert.Equal(36.5m,(await quote.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("total").GetDecimal());
        Task<HttpResponseMessage> Order(decimal expectedTotal) => buyer.PostAsJsonAsync("/api/orders",new {
            items, couponCode="deal", expectedTotal, recipientName="Buyer", city="Oslo", addressLine="1 Example", postalCode="0123" });
        (await admin.PutAsJsonAsync(path+"/DEAL/active",false)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Order(36.5m)).StatusCode);
        (await admin.PutAsJsonAsync(path+"/DEAL/active",true)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Order(1)).StatusCode);
        var response = await Order(36.5m);
        response.EnsureSuccessStatusCode();
        var order = (await response.Content.ReadFromJsonAsync<CustomerOrderDto>())!;
        Assert.Equal("DEAL",order.CouponCode);
        Assert.Equal(36.5m,order.Items.Sum(i => i.Quantity * i.UnitPrice));
        Assert.Equal(3,order.Items.Sum(i => i.Quantity));
        Assert.Equal(HttpStatusCode.BadRequest,(await Order(36.5m)).StatusCode);
        Assert.Equal(1,(await admin.GetFromJsonAsync<JsonElement>(path))[0].GetProperty("uses").GetInt32());
    }

    [Fact]
    public void ExpiredCodeRejected()
    {
        var sale = new Sale([new SaleLine(1,"AA","Test",1,10)]);
        Assert.Throws<ArgumentException>(()=>sale.ApplyCoupon(new Coupon { Code="OLD",Value=1,ExpiresUtc=DateTime.UtcNow.AddDays(-1) }));
    }
}
