using StockPilot.Application.Common;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Products;
using StockPilot.Application.Purchasing;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Products;
using StockPilot.Domain.Purchasing;

namespace StockPilot.Infrastructure.Persistence;

public sealed class PurchasingRepository(InventoryDbContext database) : IPurchasingRepository
{
    public async Task<PagedResult<Supplier>> GetSuppliersAsync(string? search, bool? active, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = database.Suppliers.AsNoTracking();
        if (active.HasValue) query = query.Where(x => x.IsActive == active.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(x => x.Name.ToUpper().Contains(term)
                || (x.Email ?? "").ToUpper().Contains(term) || (x.Phone ?? "").Contains(term));
        }
        var count = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new(items, page, pageSize, count);
    }

    public async Task SaveSupplierAsync(Supplier supplier, string action, string before, string after,
        string actorId, string actorEmail, CancellationToken cancellationToken)
    {
        database.AuditEntries.Add(new AuditEntry("Supplier", supplier.Id, supplier.Name, actorId, actorEmail,
            action, before, after));
        await database.SaveChangesAsync(cancellationToken);
    }

    public Task<Supplier?> GetSupplierAsync(int id, CancellationToken cancellationToken) =>
        database.Suppliers.SingleOrDefaultAsync(supplier => supplier.Id == id, cancellationToken);

    public Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken, int? exceptId = null)
    {
        var normalized = name.Trim().ToUpperInvariant();
        return database.Suppliers.AnyAsync(supplier => supplier.Id != exceptId && supplier.Name.ToUpper() == normalized, cancellationToken);
    }

    public async Task AddSupplierAndSaveAsync(Supplier supplier, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.Suppliers.AddAsync(supplier, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        database.AuditEntries.Add(new AuditEntry("Supplier", supplier.Id, supplier.Name, actorId, actorEmail,
            "Supplier created", "None", supplier.Name));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<PagedResult<PurchaseOrder>> GetPurchaseOrdersAsync(
        string? search, int page, int pageSize, CancellationToken cancellationToken, HistoryFilter? filter = null)
    {
        var query = database.PurchaseOrders.AsNoTracking();
        if (filter?.From is DateTime from) query = query.Where(x => x.CreatedUtc >= from);
        if (filter?.Until is DateTime until) query = query.Where(x => x.CreatedUtc < until);
        if (!string.IsNullOrEmpty(filter?.Status)) query = query.Where(x => x.Status == filter.Status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(x => x.OrderNumber.Contains(term) || x.SupplierName.ToUpper().Contains(term));
        }
        var count = await query.CountAsync(cancellationToken);
        var sorted = filter?.Descending == false ? query.OrderBy(x => x.CreatedUtc) : query.OrderByDescending(x => x.CreatedUtc);
        var orders = await sorted.ThenByDescending(x => x.Id).Include(x => x.Lines)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new(orders, page, pageSize, count);
    }

    public Task<PurchaseOrder?> GetPurchaseOrderForReceivingAsync(int id, CancellationToken cancellationToken) =>
        database.PurchaseOrders.Include(order => order.Lines)
            .SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

    public async Task AddPurchaseOrderAndSaveAsync(PurchaseOrder order, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.PurchaseOrders.AddAsync(order, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        database.AuditEntries.Add(new AuditEntry("Purchase order", order.Id, order.OrderNumber, actorId,
            actorEmail, "Purchase order created", "None", order.Status));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveReceiptAsync(PurchaseOrder order, IReadOnlyDictionary<int, Product> productsByLine,
        IReadOnlyDictionary<int, int> receivedByLineId, string oldStatus, string actorId, string actorEmail,
        CancellationToken cancellationToken)
    {
        foreach (var (lineId, quantity) in receivedByLineId)
        {
            var line = order.Lines.Single(item => item.Id == lineId);
            var product = productsByLine[lineId];
            var stockAfter = product.StockQuantity;
            database.AuditEntries.Add(new AuditEntry("Product", product.Id, $"{product.Sku} · {product.Name}",
                actorId, actorEmail, "Purchase order receipt", (stockAfter - quantity).ToString(), stockAfter.ToString()));
            database.AuditEntries.Add(new AuditEntry("Purchase order", order.Id, order.OrderNumber,
                actorId, actorEmail, "Stock received", $"{line.Sku}: {line.ReceivedQuantity - quantity}/{line.OrderedQuantity}",
                $"{line.Sku}: {line.ReceivedQuantity}/{line.OrderedQuantity}"));
        }

        try { await database.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { throw new StockConflictException(); }
    }
}
