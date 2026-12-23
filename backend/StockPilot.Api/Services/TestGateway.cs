using StockPilot.Domain.Sales;
using Stripe;
using Stripe.Checkout;

namespace StockPilot.Api.Services;

public record CheckoutResult(string Id, string? Url, string? Reference, string? Currency,
    long? Amount, string? Intent, string Status, string PaymentStatus, bool Live);
public record RefundResult(string Id, string Status);
public interface ITestGateway
{
    bool Enabled { get; }
    bool InvalidKey { get; }
    Task<CheckoutResult> Create(CustomerOrder order, CancellationToken token);
    Task<CheckoutResult> Read(string sessionId, CancellationToken token);
    Task<CheckoutResult> Expire(string sessionId, CancellationToken token);
    Task<RefundResult> Refund(TestRefund refund, CancellationToken token);
}

public sealed class TestGateway(IConfiguration config) : ITestGateway
{
    private readonly string? key = config["Stripe:SecretKey"];
    public bool Enabled => key?.StartsWith("sk_test_", StringComparison.Ordinal) == true;
    public bool InvalidKey => !string.IsNullOrWhiteSpace(key) && !Enabled;
    private StripeClient Client => Enabled ? new StripeClient(key) : throw new InvalidOperationException("Stripe test mode is unavailable.");

    private static CheckoutResult Map(Session s) => new(s.Id, s.Url, s.ClientReferenceId, s.Currency,
        s.AmountTotal, s.PaymentIntentId, s.Status, s.PaymentStatus, s.Livemode);

    public async Task<CheckoutResult> Create(CustomerOrder order, CancellationToken token)
    {
        var root = config["Frontend:BaseUrl"]!.TrimEnd('/');
        var reference = order.Sale.OrderNumber;
        var session = await new SessionService(Client).CreateAsync(CheckoutOptions(order, root),
            new RequestOptions { IdempotencyKey = "checkout-" + reference }, token);
        return Map(session);
    }

    public static SessionCreateOptions CheckoutOptions(CustomerOrder order, string root)
    {
        var sale = order.Sale;
        var reference = sale.OrderNumber;
        var metadata = new Dictionary<string,string> { ["stockpilot_order"] = reference };
        string? savings = null;
        if (sale.CouponCode is { } code)
        {
            var subtotal = sale.Total + sale.Discount;
            metadata["coupon_code"] = code;
            metadata["subtotal_usd"] = FormattableString.Invariant($"{subtotal:F2}");
            metadata["discount_usd"] = FormattableString.Invariant($"{sale.Discount:F2}");
            savings = FormattableString.Invariant($"Coupon {code} applied · USD {subtotal:F2} less USD {sale.Discount:F2}");
        }
        if (order.ShippingMethod != null)
        {
            metadata["shipping_method"] = order.ShippingMethod;
            metadata["shipping_usd"] = FormattableString.Invariant($"{order.ShippingFee:F2}");
            savings = (savings == null ? "" : savings + " · ") +
                FormattableString.Invariant($"{order.ShippingMethod} shipping USD {order.ShippingFee:F2}");
        }
        return new SessionCreateOptions {
            Metadata = metadata,
            PaymentIntentData = new SessionPaymentIntentDataOptions {
                Metadata = metadata, Description = savings == null ? $"StockPilot {reference}" : $"StockPilot {reference} · {savings}"
            },
            ClientReferenceId = reference, Mode = "payment", AllowedPaymentMethodTypes = ["card"],
            SuccessUrl = $"{root}/?payment={order.Id}", CancelUrl = $"{root}/?payment={order.Id}",
            ExpiresAt = order.CreatedUtc.AddMinutes(45),
            LineItems = [new SessionLineItemOptions {
                Quantity = 1, PriceData = new SessionLineItemPriceDataOptions {
                    Currency = "usd", UnitAmount = checked((long)(order.Total * 100m)),
                    ProductData = new SessionLineItemPriceDataProductDataOptions { Name = $"StockPilot order {reference}", Description = savings }
                }
            }]
        };
    }

    public async Task<CheckoutResult> Read(string sessionId, CancellationToken token) =>
        Map(await new SessionService(Client).GetAsync(sessionId, cancellationToken: token));

    public async Task<CheckoutResult> Expire(string sessionId, CancellationToken token) =>
        Map(await new SessionService(Client).ExpireAsync(sessionId, cancellationToken: token));

    public async Task<RefundResult> Refund(TestRefund row, CancellationToken token)
    {
        var service = new RefundService(Client);
        var result = row.ProviderId == null
            ? await service.CreateAsync(new RefundCreateOptions {
                PaymentIntent = row.Order.PaymentIntent, Amount = checked((long)(row.Amount * 100m))
            }, new RequestOptions { IdempotencyKey = $"refund-{row.Id:N}" }, token)
            : await service.GetAsync(row.ProviderId, cancellationToken: token);
        return new(result.Id, result.Status);
    }
}
