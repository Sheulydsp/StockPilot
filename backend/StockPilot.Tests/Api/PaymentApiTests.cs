using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using StockPilot.Api.Services;
using StockPilot.Application.Common;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Tests.Api;

public sealed class PaymentApiTests
{
    [Fact]
    public void StripeReceivesNetAmountAndSavingsForCheckoutAndPayment()
    {
        var sale = new Sale([new SaleLine(1,"TEST","Coffee",3,13m)]);
        sale.ApplyCoupon(new Coupon { Code="SAVE20", Percentage=true, Value=20 });
        var order = sale.PlaceForCustomer("1","buyer@example.test","Buyer","1 Street","Oslo","1234");
        var options = TestGateway.CheckoutOptions(order, "https://example.test");
        var line = Assert.Single(options.LineItems);
        Assert.Equal(3120L, line.PriceData.UnitAmount);
        Assert.Contains("SAVE20", line.PriceData.ProductData.Description);
        Assert.Equal("SAVE20", options.PaymentIntentData.Metadata["coupon_code"]);
        Assert.Equal("39.00", options.Metadata["subtotal_usd"]);
        Assert.Equal("7.80", options.PaymentIntentData.Metadata["discount_usd"]);
    }

    private sealed class Fake : ITestGateway
    {
        public bool Enabled => true;
        public bool InvalidKey => false;
        public CheckoutResult Session { get; set; } = null!;
        public int Calls;
        public Task<CheckoutResult> Create(CustomerOrder order, CancellationToken token) =>
            Task.FromResult(Session = new("cs_test_" + order.Id, "https://checkout.stripe.com/test", order.Sale.OrderNumber,
                "usd", (long)(order.Total * 100), null, "open", "unpaid", false));
        public Task<CheckoutResult> Read(string id, CancellationToken token) => Task.FromResult(Session);
        public Task<CheckoutResult> Expire(string id, CancellationToken token) =>
            Task.FromResult(Session = Session with { Status = "expired" });
        public Task<RefundResult> Refund(TestRefund refund, CancellationToken token)
        {
            Calls++;
            return Task.FromResult(new RefundResult("re_fixture", "succeeded"));
        }
    }

    [Theory]
    [InlineData("expire")]
    [InlineData("partial")]
    [InlineData("coupon")]
    [InlineData("cancel")]
    [InlineData("expressCancel")]
    [InlineData("expressReturn")]
    public async Task CheckoutVerifiesPaymentAndRefundsOnce(string scenario)
    {
        var fake = new Fake();
        using var factory = new StockPilotApiFactory { Gateway = fake };
        using var admin = factory.CreateClient();
        (await admin.PostAsJsonAsync("/api/auth/login", new { email = "admin@example.test", password = "AdminPassword123" })).EnsureSuccessStatusCode();
        async Task<HttpClient> Login(string email)
        {
            var client = factory.CreateClient();
            var credentials = new { email, password = "Customer123" };
            (await client.PostAsJsonAsync("/api/auth/register", credentials)).EnsureSuccessStatusCode();
            var token = await AuthorizationApiTests.ConfirmEmailAsync(factory, email);
            (await client.PostAsJsonAsync("/api/auth/confirm-email", new {email, token})).EnsureSuccessStatusCode();
            (await client.PostAsJsonAsync("/api/auth/login", credentials)).EnsureSuccessStatusCode();
            return client;
        }
        using var buyer = await Login("buyer@example.test");
        using var other = await Login("other@example.test");
        var express = scenario.StartsWith("express");
        var discounted = scenario == "coupon" || express;
        if (discounted)
            (await admin.PostAsJsonAsync("/api/coupons", new { code="SAVE20", percentage=true, value=20 })).EnsureSuccessStatusCode();
        var response = await buyer.PostAsJsonAsync("/api/orders",new {
            shippingMethod = express ? "Express" : "Standard", expectedShippingFee = express ? 12 : 0,
            couponCode = discounted ? "SAVE20" : null, expectedTotal = discounted ? 20 : 25,
            items = new[] {new {productId=1,quantity=2}}, recipientName="Buyer", city="Oslo", addressLine="1 Example", postalCode="0123"
        });
        response.EnsureSuccessStatusCode();
        var order = (await response.Content.ReadFromJsonAsync<CustomerOrderDto>())!;
        Assert.Equal("Pending",order.PaymentStatus);
        var url = $"/api/payments/{order.Id}/";
        Task<HttpResponseMessage> Move(string status) => admin.PutAsJsonAsync($"/api/orders/{order.Id}/status", new { status });
        Assert.Equal(HttpStatusCode.Conflict,(await Move("Processing")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await other.PostAsync(url+"checkout",null)).StatusCode);
        Assert.Equal(0,(await admin.GetFromJsonAsync<JsonElement>("/api/analytics")).GetProperty("orderCount").GetInt32());
        (await buyer.PostAsync(url+"checkout",null)).EnsureSuccessStatusCode();
        if (scenario == "expire")
        {
            (await buyer.PostAsync(url+"cancel",null)).EnsureSuccessStatusCode();
            (await buyer.PostAsync(url+"refresh",null)).EnsureSuccessStatusCode();
            Assert.Equal(24,(await admin.GetFromJsonAsync<JsonElement>("/api/products/1")).GetProperty("stockQuantity").GetInt32());
            return;
        }
        fake.Session = fake.Session with {Status="complete",PaymentStatus="paid",Intent="pi_test",Amount=2499};
        Assert.Equal(HttpStatusCode.BadGateway,(await buyer.PostAsync(url+"refresh",null)).StatusCode);
        fake.Session = fake.Session with {Amount=express ? 3200 : discounted ? 2000 : 2500};
        var payload = JsonSerializer.Serialize(new {livemode=false,type="checkout.session.completed",data=new { @object=new {id=fake.Session.Id}}});
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = Convert.ToHexStringLower(HMACSHA256.HashData("whsec_fixture"u8, Encoding.UTF8.GetBytes($"{time}.{payload}")));
        async Task<HttpResponseMessage> Notify(string value)
        {
            var message = new HttpRequestMessage(HttpMethod.Post,"/api/payments/webhook") {Content=new StringContent(payload, Encoding.UTF8,"application/json")};
            message.Headers.Add("Stripe-Signature",$"t={time},v1={value}");
            return await other.SendAsync(message);
        }
        Assert.Equal(HttpStatusCode.BadRequest,(await Notify("invalid")).StatusCode);
        (await Notify(signature)).EnsureSuccessStatusCode();
        (await Notify(signature)).EnsureSuccessStatusCode();
        Assert.Equal(1,(await admin.GetFromJsonAsync<JsonElement>("/api/analytics")).GetProperty("orderCount").GetInt32());
        if(scenario=="partial" || discounted && scenario!="expressCancel")
        {
            (await Move("Processing")).EnsureSuccessStatusCode();
            (await Move("Shipped")).EnsureSuccessStatusCode();
            (await admin.PostAsJsonAsync("/api/returns/1",new { version=0,reason="Spare",items=new[]{new ReturnItem(order.Items.Single().Id,1)}})).EnsureSuccessStatusCode();
        }
        else (await Move("Cancelled")).EnsureSuccessStatusCode();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var job = Assert.Single(db.TestRefunds);
        Assert.Equal(scenario=="expressCancel" ? 32m : discounted ? 10m : scenario=="partial"?12.5m:25m,job.Amount);
        var processor = scope.ServiceProvider.GetRequiredService<PaymentService>();
        await processor.Dispatch(job.Id,default);
        await processor.Dispatch(job.Id,default);
        Assert.Equal(1,fake.Calls);
        var orders = await buyer.GetFromJsonAsync<PagedResult<CustomerOrderDto>>("/api/orders/mine");
        Assert.Equal("Succeeded",Assert.Single(orders!.Items.Single().Refunds!).State);
    }
}
