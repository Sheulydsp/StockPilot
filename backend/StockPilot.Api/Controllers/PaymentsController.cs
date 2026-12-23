using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockPilot.Api.Services;
using StockPilot.Application.Products;

namespace StockPilot.Api.Controllers;

[ApiController, Route("api/payments")]
public sealed class PaymentsController(PaymentService payments, ITestGateway gateway, IConfiguration config) : ControllerBase
{
    [HttpGet("mode"), Authorize]
    public IActionResult Mode() => Ok(new { stripeTest = gateway.Enabled, unavailable = gateway.InvalidKey });

    [HttpPost("{id:int}/{operation}"), Authorize(Roles = StockPilotRoles.Customer)]
    public async Task<IActionResult> Update(int id, string operation, CancellationToken token)
    {
        if (operation is not ("checkout" or "refresh" or "cancel")) return NotFound();
        var user = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var order = await payments.Orders.SingleOrDefaultAsync(o => o.Id == id && o.CustomerId == user, token);
        if (order?.PaymentStatus == null) return NotFound();
        if (!gateway.Enabled) return Problem(statusCode: 503, detail: "Stripe test mode is unavailable.");
        try
        {
            var url = await payments.Sync(order, operation, token);
            return Ok(new { url, order.PaymentStatus, order.Sale.OrderNumber });
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException or StockConflictException)
        { return Problem(statusCode: 409, detail: "Order changed. Refresh the order before continuing."); }
        catch (Exception ex) when (ex is Stripe.StripeException or HttpRequestException or InvalidOperationException)
        { return Problem(statusCode: 502, detail: "Stripe could not verify this payment. Retry from My orders."); }
    }

    [HttpPost("webhook"), AllowAnonymous, RequestSizeLimit(1_000_000)]
    public async Task<IActionResult> Webhook(CancellationToken token)
    {
        var secret = config["Stripe:WebhookSecret"];
        if (!gateway.Enabled || string.IsNullOrWhiteSpace(secret)) return StatusCode(503);
        var body = await new StreamReader(Request.Body).ReadToEndAsync(token);
        try
        {
            Stripe.EventUtility.ValidateSignature(body, Request.Headers["Stripe-Signature"].ToString(), secret, 300);
            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (root.GetProperty("livemode").GetBoolean()) return BadRequest();
            if (root.GetProperty("type").GetString() is not ("checkout.session.completed" or "checkout.session.expired")) return Ok();
            var session = root.GetProperty("data").GetProperty("object").GetProperty("id").GetString();
            if (string.IsNullOrWhiteSpace(session)) return BadRequest();
            var order = await payments.Orders.SingleOrDefaultAsync(o => o.SessionId == session, token);
            if (order?.PaymentStatus == "Pending")
            {
                try { await payments.Sync(order, "refresh", token); }
                catch (Stripe.StripeException) { return StatusCode(503); }
            }
            return Ok();
        }
        catch (Exception ex) when (ex is Stripe.StripeException or JsonException or KeyNotFoundException or FormatException)
        { return BadRequest(); }
    }
}
