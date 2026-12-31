using StockPilot.Application.Products;
using StockPilot.Domain.Products;
using StockPilot.Domain.Sales;
using StockPilot.Application.Common;

namespace StockPilot.Application.Sales;

public sealed class SalesService(
    IProductRepository products,
    ISaleRepository sales,
    IOrderSettingsRepository orderSettings) : ISalesService
{
    private sealed record PreparedSale(
        Sale Sale,
        IReadOnlyList<(Product Product, int Quantity)> Items);

    public async Task<SaleReceiptDto> CreateAsync(
        CreateSaleCommand command,
        string actorId,
        string actorEmail,
        CancellationToken cancellationToken)
    {
        var prepared = await BuildSaleAsync(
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

        // Prepare sale and validate stock availability
        var prepared = await BuildSaleAsync(
            command.Items,
            cancellationToken);

        var sale = prepared.Sale;

        // Apply coupon discount
        coupon?.ApplyAndValidate(sale, command.ExpectedTotal);

        // Create customer order
        var order = sale.PlaceForCustomer(
            customerId,
            customerEmail,
            command.RecipientName.Trim(),
            command.AddressLine.Trim(),
            command.City.Trim(),
            command.PostalCode.Trim());


        // Calculate and validate shipping fee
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

        // Persist the customer order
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

    private async Task<PreparedSale> BuildSaleAsync(
        IReadOnlyList<SaleLineCommand> items,
        CancellationToken cancellationToken)
    {
        // Validate empty order
        if (items.Count == 0)
        {
            throw new ArgumentException(
                "A sale needs at least one item.",
                nameof(items));
        }

        // Validate product IDs and quantities
        if (items.Any(item =>
            item.ProductId <= 0 || item.Quantity <= 0))
        {
            throw new ArgumentException(
                "Sale items must have a valid product and quantity.",
                nameof(items));
        }

        // Combine duplicate products safely
        var requestedItems = items
            .GroupBy(item => item.ProductId)
            .Select(group =>
            {
                var total = group.Sum(
                    item => (long)item.Quantity);

                if (total > int.MaxValue)
                {
                    throw new ArgumentException(
                        "Combined quantity exceeds the allowed maximum.",
                        nameof(items));
                }

                return new SaleLineCommand(
                    group.Key,
                    (int)total);
            })
            .ToArray();

        var resolvedItems =
            new List<(Product Product, int Quantity)>(
                requestedItems.Length);

        // Retrieve products and validate stock
        foreach (var requested in requestedItems)
        {
            var product = await products.GetByIdAsync(
                requested.ProductId,
                cancellationToken);

            if (product is null || !product.IsActive)
            {
                throw new KeyNotFoundException(
                    $"Product {requested.ProductId} was not found.");
            }

            if (product.StockQuantity < requested.Quantity)
            {
                throw new InvalidOperationException(
                    $"Not enough stock for {product.Name}.");
            }

            resolvedItems.Add((
                product,
                requested.Quantity));
        }

        // Prepare sale lines without changing inventory
        var saleLines = new List<SaleLine>(
            resolvedItems.Count);

        foreach (var (product, quantity) in resolvedItems)
        {
            saleLines.Add(new SaleLine(
                product.Id,
                product.Sku,
                product.Name,
                quantity,
                product.UnitPrice,
                product.UnitCost));
        }

        return new PreparedSale(
            new Sale(saleLines),
            resolvedItems);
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