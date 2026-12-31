using StockPilot.Api.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StockPilot.Api.Contracts;
using StockPilot.Application.Sales;
using StockPilot.Application.Products;

namespace StockPilot.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/orders")]
public sealed class OrdersController(
    ISalesService sales,
    ITestGateway gateway) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = StockPilotRoles.Customer)]
    [ProducesResponseType<CustomerOrderDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CustomerOrderDto>> PlaceOrder(
    PlaceCustomerOrderRequest request,
    CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        var customerEmail = User.FindFirstValue(
            ClaimTypes.Email) ?? User.Identity?.Name ?? string.Empty;

        try
        {
            if (gateway.InvalidKey)
            {
                return Problem(
                    statusCode: 503,
                    detail: "Only Stripe test keys are supported.");
            }

            var command = new PlaceCustomerOrderCommand(
                request.Items
                    .Select(item => new SaleLineCommand(
                        item.ProductId,
                        item.Quantity))
                    .ToArray(),
                request.RecipientName,
                request.AddressLine,
                request.City,
                request.PostalCode,
                gateway.Enabled,
                request.CouponCode,
                request.ExpectedTotal,
                request.ShippingMethod,
                request.ExpectedShippingFee);

            var order = await sales.PlaceCustomerOrderAsync(
                command,
                customerId ?? string.Empty,
                customerEmail,
                cancellationToken);

            return StatusCode(
                StatusCodes.Status201Created, order);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid order",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Order rejected",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }

        catch (CouponConflictException exception)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Coupon changed",
                detail: exception.Message);
        }
        catch (StockConflictException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Stock changed",
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Product not found",
                Detail = exception.Message,
                Status = StatusCodes.Status404NotFound
            });
        }
    }

    [HttpGet("mine")]
    [Authorize(Roles = StockPilotRoles.Customer)]
    [ProducesResponseType<StockPilot.Application.Common.PagedResult<CustomerOrderDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<StockPilot.Application.Common.PagedResult<CustomerOrderDto>>> MyOrders(
        [FromQuery] CustomerOrderListPageRequest request, CancellationToken cancellationToken)
    {
        var customerId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(customerId)) return Unauthorized();
        return Ok(await sales.GetCustomerOrdersAsync(customerId, request.Page, request.PageSize, request.Search,
            request.SortBy, request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase), cancellationToken, request.Filter()));
    }

    [HttpGet]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<ActionResult<StockPilot.Application.Common.PagedResult<CustomerOrderDto>>> AllOrders(
        [FromQuery] CustomerOrderListPageRequest request, CancellationToken cancellationToken) =>
        Ok(await sales.GetAllCustomerOrdersAsync(request.Page, request.PageSize, request.Search, request.SortBy,
            request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase), cancellationToken, request.Filter()));

    [HttpPut("{id:int}/status")]
    [Authorize(Roles = StockPilotRoles.Operations)]
    public async Task<ActionResult<CustomerOrderDto>> UpdateStatus(int id, UpdateOrderStatusRequest request, CancellationToken cancellationToken)
    {
        if (!User.IsManagement() && request.Status is not ("Processing" or "Shipped" or "Delivered"))
            return Forbid();
        try
        {
            return Ok(await sales.UpdateOrderStatusAsync(id, request.Status,
            User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? "", cancellationToken, request.Courier, request.TrackingNumber));
        }
        catch (StockConflictException exception)
        { return Conflict(new ProblemDetails { Title = "Inventory changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict }); }
        catch (ArgumentException exception)
        { return BadRequest(new ProblemDetails { Title = "Invalid order status", Detail = exception.Message, Status = StatusCodes.Status400BadRequest }); }
        catch (InvalidOperationException exception)
        { return Conflict(new ProblemDetails { Title = "Order status cannot be changed", Detail = exception.Message, Status = StatusCodes.Status409Conflict }); }
        catch (KeyNotFoundException exception)
        { return NotFound(new ProblemDetails { Title = "Order not found", Detail = exception.Message, Status = StatusCodes.Status404NotFound }); }
    }
}

public sealed class UpdateOrderStatusRequest
{
    public string? Courier { get; init; }
    public string? TrackingNumber { get; init; }
    [System.ComponentModel.DataAnnotations.Required]
    public string Status { get; init; } = string.Empty;
}
