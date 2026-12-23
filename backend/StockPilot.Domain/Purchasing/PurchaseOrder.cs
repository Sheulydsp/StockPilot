namespace StockPilot.Domain.Purchasing;

public sealed class PurchaseOrder
{
    private PurchaseOrder() { }

    public PurchaseOrder(int supplierId, string supplierName, string createdByEmail,
        IReadOnlyCollection<PurchaseOrderLine> lines)
    {
        if (supplierId <= 0) throw new ArgumentOutOfRangeException(nameof(supplierId));
        if (lines.Count == 0) throw new ArgumentException("A purchase order needs at least one line.", nameof(lines));
        SupplierId = supplierId;
        SupplierName = supplierName;
        CreatedByEmail = createdByEmail;
        CreatedUtc = DateTime.UtcNow;
        OrderNumber = $"PO-{CreatedUtc:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..25].ToUpperInvariant();
        Status = "Ordered";
        Lines = lines.ToList();
    }

    public int Id { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public int SupplierId { get; private set; }
    public string SupplierName { get; private set; } = string.Empty;
    public string CreatedByEmail { get; private set; } = string.Empty;
    public DateTime CreatedUtc { get; private set; }
    public string Status { get; private set; } = string.Empty;
    public int Version { get; private set; }
    public List<PurchaseOrderLine> Lines { get; private set; } = [];

    public void Receive(IReadOnlyDictionary<int, int> quantities)
    {
        if (Status is not ("Ordered" or "Partially received"))
            throw new InvalidOperationException($"A {Status.ToLowerInvariant()} purchase order cannot receive more stock.");
        if (quantities.Count == 0 || quantities.Any(item => item.Value <= 0))
            throw new ArgumentException("Enter a positive quantity for at least one order line.", nameof(quantities));

        var linesById = Lines.ToDictionary(line => line.Id);
        foreach (var (lineId, quantity) in quantities)
        {
            var line = linesById.GetValueOrDefault(lineId)
                ?? throw new ArgumentException($"Purchase order line {lineId} was not found.", nameof(quantities));
            if (quantity > line.RemainingQuantity)
                throw new ArgumentException($"Cannot receive {quantity} units of {line.Sku}. Only {line.RemainingQuantity} remain outstanding.");
        }

        foreach (var (lineId, quantity) in quantities)
            linesById[lineId].Receive(quantity);

        Status = Lines.All(line => line.RemainingQuantity == 0) ? "Received" : "Partially received";
        Version++;
    }
}

public sealed class PurchaseOrderLine
{
    private PurchaseOrderLine() { }

    public PurchaseOrderLine(int productId, string sku, string productName, int orderedQuantity, decimal unitCost)
    {
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        if (orderedQuantity <= 0) throw new ArgumentOutOfRangeException(nameof(orderedQuantity));
        if (unitCost <= 0) throw new ArgumentOutOfRangeException(nameof(unitCost));
        ProductId = productId;
        Sku = sku;
        ProductName = productName;
        OrderedQuantity = orderedQuantity;
        UnitCost = unitCost;
    }

    public int Id { get; private set; }
    public int PurchaseOrderId { get; private set; }
    public int ProductId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string ProductName { get; private set; } = string.Empty;
    public int OrderedQuantity { get; private set; }
    public int ReceivedQuantity { get; private set; }
    public decimal UnitCost { get; private set; }
    public int RemainingQuantity => OrderedQuantity - ReceivedQuantity;

    internal void Receive(int quantity)
    {
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (quantity > RemainingQuantity)
            throw new InvalidOperationException($"Cannot receive {quantity} units of {Sku}; only {RemainingQuantity} remain outstanding.");
        ReceivedQuantity += quantity;
    }
}
