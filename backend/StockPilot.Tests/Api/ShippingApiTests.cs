using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using StockPilot.Application.Sales;
using StockPilot.Api.Services;
using StockPilot.Domain.Sales;

namespace StockPilot.Tests.Api;

public class ShippingApiTests
{
    [Fact]
    public async Task ShippingIsValidatedAndPreservedAndTrackingReachesCustomer()
    {
        using var factory = new StockPilotApiFactory();
        using var admin = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new { email="admin@example.test", password="AdminPassword123" })).EnsureSuccessStatusCode();
        using var buyer = await ProfileApiTests.Buyer(factory,"ship@example.test");
        var rates = new { standard=5m, express=(decimal?)9m, freeFrom=25m };
        Assert.Equal(HttpStatusCode.Forbidden,(await buyer.PutAsJsonAsync("/api/shipping",rates)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PutAsJsonAsync("/api/shipping",rates with { standard=-1 })).StatusCode);
        (await admin.PutAsJsonAsync("/api/shipping",rates)).EnsureSuccessStatusCode();
        Task<HttpResponseMessage> Buy(string shippingMethod, int quantity, decimal expectedShippingFee) =>
            buyer.PostAsJsonAsync("/api/orders",new { shippingMethod, expectedShippingFee,
                items=new[]{new {productId=1,quantity}},recipientName="Buyer",city="Oslo",addressLine="12 Road",postalCode="0123" });
        Assert.Equal(HttpStatusCode.BadRequest,(await Buy("Express",1,0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await Buy("Other",1,0)).StatusCode);
        (await Buy("Standard",2,0)).EnsureSuccessStatusCode();
        var placed = await Buy("Express",1,9);
        placed.EnsureSuccessStatusCode();
        var order = (await placed.Content.ReadFromJsonAsync<CustomerOrderDto>())!;
        Assert.Equal(21.50m,order.Total);
        (await admin.PutAsJsonAsync("/api/shipping",rates with { express=null })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await Buy("Express",1,9)).StatusCode);
        var path = $"/api/orders/{order.Id}/status";
        (await admin.PutAsJsonAsync(path,new {status="Processing"})).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest,(await admin.PutAsJsonAsync(path,new {status="Shipped",courier="Post"})).StatusCode);
        (await admin.PutAsJsonAsync(path,new {status="Shipped",courier="Post",trackingNumber="ABC123"})).EnsureSuccessStatusCode();
        var result = await buyer.GetFromJsonAsync<JsonElement>("/api/orders/mine");
        var row = result.GetProperty("items").EnumerateArray().Single(o=>o.GetProperty("id").GetInt32()==order.Id);
        Assert.Equal(9m,row.GetProperty("shippingFee").GetDecimal());
        Assert.Equal("ABC123",row.GetProperty("trackingNumber").GetString());
        Assert.Contains("ABC123",await buyer.GetStringAsync("/api/customer/notifications"));
    }

    [Fact]
    public void ThresholdUsesDiscountedSubtotalAndStripeIncludesShipping()
    {
        var sale = new Sale([new SaleLine(1,"TEST","Coffee",2,50)]);
        sale.ApplyCoupon(new Coupon { Code="SAVE20", Percentage=true, Value=20 });
        var order = sale.PlaceForCustomer("1","buyer@example.test","Buyer","1 Street","Oslo","1234");
        order.SelectDelivery(new ShippingRates { FreeFrom=90,Standard=5 },"Standard",5);
        var session = TestGateway.CheckoutOptions(order,"https://example.test");
        Assert.Equal(8500L,Assert.Single(session.LineItems).PriceData.UnitAmount);
        Assert.Equal("5.00",session.PaymentIntentData.Metadata["shipping_usd"]);
    }
}
