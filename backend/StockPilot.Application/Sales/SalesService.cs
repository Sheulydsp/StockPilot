using StockPilot.Application.Products;
using StockPilot.Domain.Sales;
using StockPilot.Application.Common;

namespace StockPilot.Application.Sales;

public sealed class SalesService(
    ISaleProductLookup products,
    ISaleRepository sales,
    IOrderSettingsRepository orderSettings) : ISalesService
{


    public async Task<SaleReceiptDto> CreateAsync(
    CreateSaleCommand command,
    string actorId,
    string actorEmail,
    CancellationToken cancellationToken)
    {
        var prepared = await SalePreparationService.PrepareAsync(
            products,
            command.Items,
            cancellationToken);

        ReduceStock(prepared);

        await sales.AddAndSaveAsync(
            prepared.Sale,
            actorId,
            actorEmail,
            cancellationToken);

        return ToReceipt(prepared.Sale);
    }

    public async Task<CustomerOrderDto> PlaceCustomerOrderAsync(
    PlaceCustomerOrderCommand command,
    string customerId,
    string customerEmail,
    CancellationToken cancellationToken)
    {
        // Validate customer identity
        if (string.IsNullOrWhiteSpace(customerId))
        {
            throw new ArgumentException(
                "A signed-in customer is required.",
                nameof(customerId));
        }

        // Retrieve coupon when supplied
        Coupon? coupon = null;

        if (command.CouponCode != null)
        {
            var couponCode = command.CouponCode
                .Trim()
                .ToUpperInvariant();

            coupon = await orderSettings.GetCouponByCodeAsync(
                couponCode,
                cancellationToken)
                ?? throw new ArgumentException(
                    "Unknown coupon code.");
        }

        // Retrieve shipping settings
        var rates = await orderSettings.GetShippingRatesAsync(
            cancellationToken)
            ?? throw new InvalidOperationException(
                "Shipping settings are unavailable.");

        // Prepare sale using shared preparation logic
        var prepared = await SalePreparationService.PrepareAsync(
            products,
            command.Items,
            cancellationToken);

        var sale = prepared.Sale;

        // Apply and validate coupon
        coupon?.ApplyAndValidate(
            sale,
            command.ExpectedTotal);

        // Create customer order
        var order = sale.PlaceForCustomer(
            customerId,
            customerEmail,
            command.RecipientName.Trim(),
            command.AddressLine.Trim(),
            command.City.Trim(),
            command.PostalCode.Trim());

        // Validate shipping fee
        order.SelectDelivery(
            rates,
            command.ShippingMethod,
            command.ExpectedShippingFee);

        // Reserve order for Stripe checkout
        if (command.StripeTest)
        {
            order.ReserveForCheckout();
        }

        // Reduce stock after successful validation
        ReduceStock(prepared);

        // Record coupon usage
        coupon?.RecordUse(sale);

        // Persist customer order
        await sales.AddCustomerOrderAndSaveAsync(
            sale,
            cancellationToken);

        return ToOrderDto(order);
    }

    public async Task<PagedResult<CustomerOrderDto>>
        GetCustomerOrdersAsync(
            string customerId,
            int page,
            int pageSize,
            string? search,
            string sortBy,
            bool descending,
            CancellationToken cancellationToken,
            HistoryFilter? filter = null)
    {
        var orders = await sales.GetCustomerOrdersAsync(
            customerId,
            page,
            pageSize,
            search,
            sortBy,
            descending,
            cancellationToken,
            filter);

        return new PagedResult<CustomerOrderDto>(
            orders.Items.Select(ToOrderDto).ToArray(),
            orders.Page,
            orders.PageSize,
            orders.TotalCount);
    }

    public async Task<PagedResult<CustomerOrderDto>>
        GetAllCustomerOrdersAsync(
            int page,
            int pageSize,
            string? search,
            string sortBy,
            bool descending,
            CancellationToken cancellationToken,
            HistoryFilter? filter = null)
    {
        var orders = await sales.GetAllCustomerOrdersAsync(
            page,
            pageSize,
            search,
            sortBy,
            descending,
            cancellationToken,
            filter);

        return new PagedResult<CustomerOrderDto>(
            orders.Items.Select(ToOrderDto).ToArray(),
            orders.Page,
            orders.PageSize,
            orders.TotalCount);
    }

    public async Task<CustomerOrderDto> UpdateOrderStatusAsync(
        int id,
        string status,
        string actorId,
        string actorEmail,
        CancellationToken cancellationToken,
        string? courier = null,
        string? trackingNumber = null)
    {
        var order = await sales.GetCustomerOrderByIdAsync(
            id,
            cancellationToken)
            ?? throw new KeyNotFoundException(
                $"Order {id} was not found.");

        var oldStatus = order.Status;

        order.UpdateStatus(
            status,
            courier,
            trackingNumber);

        await sales.SaveOrderStatusChangeAsync(
            order,
            oldStatus,
            actorId,
            actorEmail,
            cancellationToken);

        return ToOrderDto(order);
    }



    private static void ReduceStock(PreparedSale prepared)
    {
        foreach (var (product, quantity) in prepared.Items)
        {
            product.AdjustStock(-quantity);
        }
    }

    private static SaleReceiptDto ToReceipt(Sale sale) =>
        new(
            sale.Id,
            sale.OrderNumber,
            sale.CreatedUtc,
            sale.Total,
            sale.Items.Select(item => new SaleLineDto(
                item.Sku,
                item.ProductName,
                item.Quantity,
                item.UnitPrice,
                item.UnitPrice * item.Quantity))
            .ToArray());

    private static CustomerOrderDto ToOrderDto(
        CustomerOrder order) =>
        new(
            order.Id,
            order.Sale.OrderNumber,
            order.CreatedUtc,
            order.Status,
            order.CustomerEmail,
            order.Total,
            order.RecipientName,
            order.AddressLine,
            order.City,
            order.PostalCode,

            order.Sale.Items.Select(item => new SaleLineDto(
                item.Sku,
                item.ProductName,
                item.Quantity,
                item.UnitPrice,
                item.UnitPrice * item.Quantity,
                item.Id,
                order.Sale.Available(item)))
            .ToArray(),

            order.Sale.ReturnVersion,

            order.Sale.Requests
                .OrderByDescending(r => r.Id)
                .Select(r => RequestDto.From(
                    r,
                    order.Sale,
                    order.CustomerEmail))
                .ToArray(),

            order.Sale.Returns
                .Select(r => r.Id)
                .OrderDescending()
                .ToArray(),

            order.PaymentStatus,
            order.PaidUtc,

            order.Refunds
                .OrderByDescending(r => r.CreatedUtc)
                .Select(r => new RefundRow(
                    r.Amount,
                    r.State,
                    r.CreatedUtc))
                .ToArray(),

            order.Sale.CouponCode,
            order.Sale.Discount,
            order.ShippingMethod,
            order.ShippingFee,
            order.Courier,
            order.TrackingNumber);
}