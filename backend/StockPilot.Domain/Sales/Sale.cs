namespace StockPilot.Domain.Sales;

public sealed class Sale
{
    private Sale() { }

    public Sale(IReadOnlyCollection<SaleLine> lines)
    {
        if (lines.Count == 0) throw new ArgumentException("A sale needs at least one line.", nameof(lines));
        Items = lines.ToList();
        CreatedUtc = DateTime.UtcNow;
        OrderNumber = $"SP-{CreatedUtc:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..25].ToUpperInvariant();
    }

    public int Id { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public DateTime CreatedUtc { get; private set; }
    public List<SaleLine> Items { get; private set; } = [];
    public CustomerOrder? CustomerOrder { get; private set; }
    public int ReturnVersion { get; private set; }
    public List<SaleReturn> Returns { get; private set; } = [];

    public List<ReturnRequest> Requests { get; private set; } = [];

    public int Available(SaleLine line) => line.Quantity - line.ReturnedQuantity -
        Requests.Where(r => r.IsOpen).SelectMany(r => r.Lines)
            .Where(l => l.SaleLineId == line.Id).Sum(l => l.Received ?? l.Quantity);

    public ReturnRequest RequestReturn(string reason, IReadOnlyDictionary<int, int> quantities)
    {
        if (CustomerOrder?.Status is not ("Shipped" or "Delivered")) throw new ArgumentException("Only shipped orders can be returned.");
        ValidateReturn(reason, quantities);
        var request = new ReturnRequest(reason, quantities);
        Requests.Add(request);
        ReturnVersion++;
        return request;
    }

    public void ChangeRequest(ReturnRequest request, string next, string? explanation, IReadOnlyDictionary<int, Inspection>? inspection)
    {
        if (!Requests.Contains(request)) throw new ArgumentException("Unknown request.");
        request.Transition(next, explanation, inspection);
        ReturnVersion++;
    }

    public SaleReturn RefundRequest(ReturnRequest request, string actorEmail)
    {
        if (!Requests.Contains(request) || request.Status != "Received")
            throw new ArgumentException("Receive and inspect the returned items before recording a refund.");
        var receipt = ApplyReturn(request.Reason, request.Lines.Where(l => l.Received > 0)
            .ToDictionary(l => l.SaleLineId, l => l.Received!.Value), actorEmail);
        request.Complete(receipt);
        return receipt;
    }

    private void ValidateReturn(string reason, IReadOnlyDictionary<int, int> quantities)
    {
        if (CustomerOrder is not null && CustomerOrder.Status is not ("Shipped" or "Delivered"))
            throw new ArgumentException("Only shipped customer orders can be returned.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
            throw new ArgumentException("Enter a return reason of up to 300 characters.");
        if (quantities.Count == 0) throw new ArgumentException("Choose at least one item to return.");

        var byId = Items.ToDictionary(l => l.Id);
        foreach (var (id, quantity) in quantities)
        {
            if (!byId.TryGetValue(id, out var line))
                throw new ArgumentException("The selected item does not belong to this sale.");
            var available = Available(line);
            if (quantity <= 0 || quantity > available)
                throw new ArgumentException($"Invalid return quantity for {line.Sku}. Only {available} available.");
        }
    }

    public SaleReturn RecordReturn(string reason, IReadOnlyDictionary<int, int> quantities, string actorEmail)
    {
        ValidateReturn(reason, quantities);
        return ApplyReturn(reason, quantities, actorEmail);
    }

    private SaleReturn ApplyReturn(string reason, IReadOnlyDictionary<int, int> quantities, string actorEmail)
    {
        var byId = Items.ToDictionary(l => l.Id);
        var lines = quantities.Select(q => new ReturnLine(byId[q.Key], q.Value)).ToList();
        foreach (var line in lines) byId[line.SaleLineId].AddReturned(line.Quantity);
        var receipt = new SaleReturn(reason, actorEmail, lines);
        Returns.Add(receipt);
        ReturnVersion++;
        return receipt;
    }

    public string? CouponCode { get; private set; }
    public decimal Discount { get; private set; }

    public void ApplyCoupon(Coupon coupon)
    {
        if (Id != 0 || CouponCode != null) throw new InvalidOperationException("Only one coupon per new order is allowed.");
        var subtotal = Total;
        var discount = coupon.Calculate(subtotal);
        var allocated = 0m;
        var running = 0m;
        var net = new List<SaleLine>();
        // Round cumulative allocations to avoid losing cents. Split at most once per SKU
        // so every returned unit has an exact, refundable price.
        foreach (var row in Items.OrderBy(l => l.ProductId))
        {
            running += row.UnitPrice * row.Quantity;
            var target = decimal.Round(running / subtotal * discount, 2, MidpointRounding.AwayFromZero);
            var cents = (row.UnitPrice * row.Quantity - target + allocated) * 100m;
            allocated = target;
            var price = decimal.Floor(cents / row.Quantity) / 100m;
            var extra = (int)(cents % row.Quantity);
            if (price < 0.01m) throw new ArgumentException("The discount must leave at least one cent per item.");
            void Add(int quantity, decimal amount) => net.Add(new SaleLine(row.ProductId, row.Sku,
                row.ProductName, quantity, amount, row.UnitCost));
            Add(row.Quantity - extra, price);
            if (extra > 0) Add(extra, price + 0.01m);
        }
        Items = net;
        CouponCode = coupon.Code;
        Discount = discount;
    }

    public decimal Total => Items.Sum(item => item.UnitPrice * item.Quantity);

    public CustomerOrder PlaceForCustomer(string customerId, string customerEmail, string recipientName,
        string addressLine, string city, string postalCode) =>
        CustomerOrder = new CustomerOrder(this, customerId, customerEmail, recipientName, addressLine, city, postalCode);
}

public sealed class CustomerOrder
{
    public static readonly string[] AllowedStatuses = ["Placed", "Processing", "Shipped", "Delivered", "Cancelled"];
    private CustomerOrder() { }

    internal CustomerOrder(Sale sale, string customerId, string customerEmail, string recipientName,
        string addressLine, string city, string postalCode)
    {
        Sale = sale;
        CustomerId = customerId;
        CustomerEmail = customerEmail;
        RecipientName = recipientName;
        AddressLine = addressLine;
        City = city;
        PostalCode = postalCode;
        CreatedUtc = DateTime.UtcNow;
        Status = "Placed";
    }

    public int Id { get; private set; }
    public int SaleId { get; private set; }
    public Sale Sale { get; private set; } = null!;
    public string CustomerId { get; private set; } = string.Empty;
    public string CustomerEmail { get; private set; } = string.Empty;
    public string RecipientName { get; private set; } = string.Empty;
    public string AddressLine { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public string PostalCode { get; private set; } = string.Empty;
    public DateTime CreatedUtc { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public int StatusVersion { get; private set; }
    public string? PaymentStatus { get; private set; }
    public string? SessionId { get; private set; }
    public string? PaymentIntent { get; private set; }
    public DateTime? PaidUtc { get; private set; }
    public List<TestRefund> Refunds { get; private set; } = [];

    public string? ShippingMethod { get; private set; }
    public decimal ShippingFee { get; private set; }
    public string? Courier { get; private set; }
    public string? TrackingNumber { get; private set; }
    public decimal Total => Sale.Total + ShippingFee;

    public void SelectDelivery(ShippingRates rates, string method, decimal expectedFee)
    {
        if (Id != 0 || ShippingMethod != null) throw new InvalidOperationException("Delivery is already selected.");
        var fee = rates.Fee(method, Sale.Total);
        if (fee != expectedFee) throw new ArgumentException("Shipping rates changed. Refresh delivery options before ordering.");
        ShippingMethod = method;
        ShippingFee = fee;
    }

    public void ReserveForCheckout()
    {
        if (Total < 0.50m || Total > 999999.99m || decimal.Round(Total, 2) != Total)
            throw new ArgumentException("Stripe test orders must be between $0.50 and $999,999.99.");
        PaymentStatus = "Pending";
    }

    public void AttachCheckout(string session)
    {
        if (PaymentStatus != "Pending" || SessionId != null) throw new InvalidOperationException();
        SessionId = session;
        StatusVersion++;
    }

    public void ConfirmPayment(string intent)
    {
        if (PaymentStatus != "Pending" || SessionId == null || string.IsNullOrWhiteSpace(intent))
            throw new InvalidOperationException();
        PaymentIntent = intent;
        PaymentStatus = "Paid";
        PaidUtc = DateTime.UtcNow;
        StatusVersion++;
    }

    public void ExpireReservation()
    {
        if (PaymentStatus != "Pending") throw new InvalidOperationException();
        PaymentStatus = "Expired";
        UpdateStatus("Cancelled");
    }

    public void UpdateStatus(string status, string? courier = null, string? trackingNumber = null)
    {
        if (PaymentStatus == "Pending") throw new InvalidOperationException("Payment is still pending.");
        if (!AllowedStatuses.Contains(status, StringComparer.Ordinal))
            throw new ArgumentException("Choose Placed, Processing, Shipped, Delivered, or Cancelled.", nameof(status));
        if (status == "Delivered" && Status != "Shipped")
            throw new InvalidOperationException("Only a shipped order can be marked delivered.");
        if (Status is "Delivered" or "Cancelled" || (Status == "Shipped" && status != "Delivered"))
            throw new InvalidOperationException($"A {Status.ToLowerInvariant()} order cannot be changed.");
        if (Status == status) return;
        if (Status == "Placed" && status == "Shipped")
            throw new InvalidOperationException("Move an order to Processing before marking it Shipped.");
        if (Status == "Processing" && status == "Placed")
            throw new InvalidOperationException("An order cannot move back to Placed.");
        if (status == "Shipped" && (courier != null || trackingNumber != null))
        {
            if (string.IsNullOrWhiteSpace(courier) || string.IsNullOrWhiteSpace(trackingNumber)
                || courier.Length > 80 || trackingNumber.Length > 100 ||
                courier.Any(char.IsControl) || trackingNumber.Any(char.IsControl))
                throw new ArgumentException("Enter both courier and tracking number.");
            Courier = courier.Trim();
            TrackingNumber = trackingNumber.Trim();
        }
        Status = status;
        StatusVersion++;
    }
}

public sealed class SaleLine
{
    private SaleLine() { }

    public SaleLine(int productId, string sku, string productName, int quantity, decimal unitPrice, decimal? unitCost = null)
    {
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (unitPrice < 0) throw new ArgumentOutOfRangeException(nameof(unitPrice));

        ProductId = productId;
        Sku = sku;
        ProductName = productName;
        Quantity = quantity;
        UnitPrice = unitPrice;
        UnitCost = unitCost;
    }

    public int Id { get; private set; }
    public int SaleId { get; private set; }
    public int ProductId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string ProductName { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public int ReturnedQuantity { get; private set; }
    internal void AddReturned(int quantity) => ReturnedQuantity += quantity;
    public decimal? UnitCost { get; private set; }
    public void CorrectUnitCost(decimal value)
    {
        if (value < 0 || decimal.Round(value, 2) != value)
            throw new ArgumentOutOfRangeException(nameof(value));
        UnitCost = value;
    }

    public decimal UnitPrice { get; private set; }
}
