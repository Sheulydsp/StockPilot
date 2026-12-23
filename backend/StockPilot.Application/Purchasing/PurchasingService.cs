using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Domain.Products;
using StockPilot.Domain.Purchasing;

namespace StockPilot.Application.Purchasing;

public sealed class DuplicateSupplierException()
    : InvalidOperationException("A supplier with this name already exists.");

public sealed class PurchasingService(IPurchasingRepository purchasing, IProductRepository products) : IPurchasingService
{
    public async Task<PagedResult<SupplierDto>> GetSuppliersAsync(string? search, bool? active, int page, int pageSize, CancellationToken cancellationToken)
    {
        var result = await purchasing.GetSuppliersAsync(search, active, page, pageSize, cancellationToken);
        return new(result.Items.Select(ToDto).ToArray(), page, pageSize, result.TotalCount);
    }

    public async Task<SupplierDto> UpdateSupplierAsync(int id, CreateSupplierCommand command, string actorId,
        string actorEmail, CancellationToken cancellationToken)
    {
        var supplier = await purchasing.GetSupplierAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Supplier not found.");
        if (await purchasing.SupplierNameExistsAsync(command.Name, cancellationToken, id))
            throw new DuplicateSupplierException();
        var before = ToDto(supplier);
        supplier.Update(command.Name, command.Email, command.Phone);
        var after = ToDto(supplier);
        if (before != after)
        {
            var changes = new List<string>();
            if (before.Email != after.Email) changes.Add("email");
            if (before.Phone != after.Phone) changes.Add("phone");
            var action = changes.Count == 0 ? "Supplier renamed" : "Supplier updated: " + string.Join(", ", changes);
            await purchasing.SaveSupplierAsync(supplier, action, before.Name, after.Name, actorId, actorEmail, cancellationToken);
        }
        return after;
    }

    public async Task<SupplierDto> SetSupplierActiveAsync(int id, bool active, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        var supplier = await purchasing.GetSupplierAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException("Supplier not found.");
        if (supplier.IsActive != active)
        {
            supplier.SetActive(active);
            await purchasing.SaveSupplierAsync(supplier, active ? "Supplier activated" : "Supplier deactivated",
                active ? "Inactive" : "Active", active ? "Active" : "Inactive", actorId, actorEmail, cancellationToken);
        }
        return ToDto(supplier);
    }

    public async Task<SupplierDto> CreateSupplierAsync(CreateSupplierCommand command, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        if (await purchasing.SupplierNameExistsAsync(command.Name, cancellationToken))
            throw new DuplicateSupplierException();
        var supplier = new Supplier(command.Name, command.Email, command.Phone);
        await purchasing.AddSupplierAndSaveAsync(supplier, actorId, actorEmail, cancellationToken);
        return ToDto(supplier);
    }

    public async Task<PagedResult<PurchaseOrderDto>> GetPurchaseOrdersAsync(
        string? search, int page, int pageSize, CancellationToken cancellationToken, HistoryFilter? filter = null)
    {
        var result = await purchasing.GetPurchaseOrdersAsync(search, page, pageSize, cancellationToken, filter);
        return new(result.Items.Select(ToDto).ToArray(), page, pageSize, result.TotalCount);
    }

    public async Task<PurchaseOrderDto> CreatePurchaseOrderAsync(CreatePurchaseOrderCommand command, string actorId,
        string actorEmail, CancellationToken cancellationToken)
    {
        if (command.Items.Count == 0) throw new ArgumentException("Add at least one product to the purchase order.", nameof(command));
        if (command.Items.Any(item => item is null || item.ProductId <= 0 || item.Quantity <= 0 || item.UnitCost <= 0))
            throw new ArgumentException("Each purchase order line needs a product, positive quantity, and positive unit cost.", nameof(command));
        if (command.Items.Any(item => item.UnitCost > 9999999999999999.99m || decimal.Round(item.UnitCost, 2) != item.UnitCost))
            throw new ArgumentException("Use at most 16 whole digits and two decimal places for unit cost.");
        if (command.Items.Select(item => item.ProductId).Distinct().Count() != command.Items.Count)
            throw new ArgumentException("A product can only appear once in a purchase order.", nameof(command));

        // The web client calculates previews in integer cents.
        if (command.Items.Sum(item => item.UnitCost * item.Quantity) > 90071992547409.91m)
            throw new ArgumentException("Order total exceeds the supported currency range.");

        var supplier = await purchasing.GetSupplierAsync(command.SupplierId, cancellationToken)
            ?? throw new KeyNotFoundException("The selected supplier was not found.");
        if (!supplier.IsActive) throw new InactiveSupplierException();

        var lines = new List<PurchaseOrderLine>(command.Items.Count);
        foreach (var item in command.Items)
        {
            var product = await products.GetByIdAsync(item.ProductId, cancellationToken);
            if (product is null || !product.IsActive)
                throw new KeyNotFoundException($"Product {item.ProductId} was not found or is inactive.");
            lines.Add(new PurchaseOrderLine(product.Id, product.Sku, product.Name, item.Quantity, item.UnitCost));
        }

        var order = new PurchaseOrder(supplier.Id, supplier.Name, actorEmail, lines);
        await purchasing.AddPurchaseOrderAndSaveAsync(order, actorId, actorEmail, cancellationToken);
        return ToDto(order);
    }

    public async Task<PurchaseOrderDto> ReceivePurchaseOrderAsync(int id, ReceivePurchaseOrderCommand command,
        string actorId, string actorEmail, CancellationToken cancellationToken)
    {
        var order = await purchasing.GetPurchaseOrderForReceivingAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException($"Purchase order {id} was not found.");
        if (order.Version != command.Version || order.Status == "Received")
            throw new StockConflictException();

        var received = new Dictionary<int, int>();
        if (command.Items.Count == 0 || command.Items.Any(item => item is null || item.Quantity <= 0
            || !received.TryAdd(item.LineId, item.Quantity)))
            throw new ArgumentException("Enter positive quantities for one or more distinct purchase order lines.");

        var productsByLine = new Dictionary<int, Product>();
        foreach (var line in order.Lines.Where(line => received.ContainsKey(line.Id)))
        {
            var product = await products.GetByIdAsync(line.ProductId, cancellationToken)
                ?? throw new KeyNotFoundException($"Product {line.Sku} was not found.");
            if (received[line.Id] > int.MaxValue - product.StockQuantity)
                throw new ArgumentException($"Receiving {line.Sku} would exceed the maximum stock quantity.");
            productsByLine[line.Id] = product;
        }
        if (productsByLine.Count != received.Count)
            throw new ArgumentException("One or more purchase order lines do not belong to this order.", nameof(command));

        var oldStatus = order.Status;
        order.Receive(received);
        foreach (var line in order.Lines.Where(l => received.ContainsKey(l.Id)))
        {
            var product = productsByLine[line.Id];
            product.AdjustStock(received[line.Id]);
            product.SetUnitCost(line.UnitCost);
        }
        await purchasing.SaveReceiptAsync(order, productsByLine, received, oldStatus, actorId, actorEmail, cancellationToken);
        return ToDto(order);
    }

    private static SupplierDto ToDto(Supplier supplier) =>
        new(supplier.Id, supplier.Name, supplier.Email, supplier.Phone, supplier.IsActive);

    private static PurchaseOrderDto ToDto(PurchaseOrder order) =>
        new(order.Id, order.OrderNumber, order.SupplierId, order.SupplierName, order.CreatedByEmail, order.CreatedUtc,
            order.Status, order.Version, order.Lines.OrderBy(line => line.Id).Select(line => new PurchaseOrderLineDto(line.Id,
                line.ProductId, line.Sku, line.ProductName, line.OrderedQuantity, line.ReceivedQuantity,
                line.RemainingQuantity, line.UnitCost)).ToArray());
}
