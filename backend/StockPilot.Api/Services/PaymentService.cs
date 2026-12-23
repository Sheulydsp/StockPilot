using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Common;
using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Services;

public sealed class PaymentService(InventoryDbContext db, ITestGateway gateway, ISaleRepository sales, ICustomerUpdates updates)
{
    public IQueryable<CustomerOrder> Orders => db.CustomerOrders.Include(o => o.Sale).ThenInclude(s => s.Items);

    public async Task<string?> Sync(CustomerOrder order, string action, CancellationToken token)
    {
        if (order.PaymentStatus != "Pending") return null;
        CheckoutResult checkout;
        if (order.SessionId == null)
        {
            // A URL is only released after the session ID is persisted.
            if (action == "cancel" || order.CreatedUtc.AddMinutes(14) <= DateTime.UtcNow)
            {
                await Release(order, token);
                return null;
            }
            if (action != "checkout") return null;
            checkout = await gateway.Create(order, token);
            order.AttachCheckout(checkout.Id);
        }
        else
        {
            checkout = await gateway.Read(order.SessionId, token);
            if (action == "cancel" && checkout.Status == "open")
                checkout = await gateway.Expire(order.SessionId, token);
        }

        if (checkout.Live || checkout.Id != order.SessionId || checkout.Reference != order.Sale.OrderNumber ||
            checkout.Currency != "usd" || checkout.Amount != order.Total * 100m)
            throw new InvalidOperationException("Checkout details did not match.");
        if (checkout.Status == "expired" && checkout.PaymentStatus == "unpaid")
        {
            await Release(order, token);
            return null;
        }
        if (checkout.Status == "complete" && checkout.PaymentStatus == "paid" && checkout.Intent != null)
        {
            order.ConfirmPayment(checkout.Intent);
            db.CustomerNotifications.Add(new(order.CustomerId, order.Sale.OrderNumber,
                "Test payment confirmed", $"Stripe confirmed USD {order.Total:F2}."));
            await db.SaveChangesAsync(token);
            await updates.NotifyAsync(order.CustomerId);
            return null;
        }
        await db.SaveChangesAsync(token);
        return action == "checkout" && checkout.Status == "open" ? checkout.Url : null;
    }

    private async Task Release(CustomerOrder order, CancellationToken token)
    {
        order.ExpireReservation();
        await sales.SaveOrderStatusChangeAsync(order, "Placed", "checkout", "checkout@stockpilot.local", token);
    }

    public async Task Dispatch(Guid id, CancellationToken token)
    {
        var refund = await db.TestRefunds.Include(r => r.Order).ThenInclude(o => o.Sale)
            .SingleAsync(r => r.Id == id, token);
        if (refund.State is not ("Queued" or "Pending") || refund.NextAttemptUtc > DateTime.UtcNow) return;
        // Lease the job before network I/O. Replays use the same Stripe idempotency key.
        refund.NextAttemptUtc = DateTime.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync(token);
        if (refund.ProviderId == null && refund.CreatedUtc < DateTime.UtcNow.AddHours(-23))
            refund.State = "Needs review";
        else
        {
            var result = await gateway.Refund(refund, token);
            refund.ProviderId = result.Id;
            refund.State = result.Status switch {
                "succeeded" => "Succeeded", "pending" => "Pending", _ => "Needs review"
            };
        }
        var order = refund.Order;
        if (refund.State != "Pending")
            db.CustomerNotifications.Add(new(order.CustomerId, order.Sale.OrderNumber,
                "Test refund update", $"USD {refund.Amount:F2} · {refund.State}"));
        await db.SaveChangesAsync(token);
        if (refund.State != "Pending") await updates.NotifyAsync(order.CustomerId);
    }
}
