namespace StockPilot.Application.Purchasing;

public sealed record SupplierDto(int Id, string Name, string? Email, string? Phone, bool IsActive);
public sealed record CreateSupplierCommand(string Name, string? Email, string? Phone);
public sealed record PurchaseOrderLineCommand(int ProductId, int Quantity, decimal UnitCost);
public sealed record CreatePurchaseOrderCommand(int SupplierId, IReadOnlyList<PurchaseOrderLineCommand> Items);
public sealed record ReceivePurchaseOrderLineCommand(int LineId, int Quantity);
public sealed record ReceivePurchaseOrderCommand(int Version, IReadOnlyList<ReceivePurchaseOrderLineCommand> Items);
public sealed record PurchaseOrderLineDto(int Id, int ProductId, string Sku, string ProductName,
    int OrderedQuantity, int ReceivedQuantity, int RemainingQuantity, decimal UnitCost)
{
    public decimal LineTotal => OrderedQuantity * UnitCost;
}
public sealed record PurchaseOrderDto(int Id, string OrderNumber, int SupplierId, string SupplierName,
    string CreatedByEmail, DateTime CreatedUtc, string Status, int Version, IReadOnlyList<PurchaseOrderLineDto> Items)
{
    public decimal Total => Items.Sum(item => item.LineTotal);
}

public sealed class InactiveSupplierException()
    : InvalidOperationException("Inactive suppliers cannot receive new purchase orders.");
