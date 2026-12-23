using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Common;
using StockPilot.Application.Products;
using StockPilot.Application.Sales;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Sales;

namespace StockPilot.Infrastructure.Persistence;

public sealed partial class ReturnRepository(InventoryDbContext db, ICustomerUpdates updates) : IReturnRepository, IReturnRequests
{
    private IQueryable<Sale> Sales => db.Sales.Include(s => s.CustomerOrder).Include(s => s.Items)
        .Include(s => s.Requests).ThenInclude(r => r.Lines)
        .Include(s => s.Returns).ThenInclude(r => r.Lines).AsSplitQuery();

    public async Task<PagedResult<ReturnSale>> ListAsync(string? search, bool returnedOnly, int page, int pageSize,
        CancellationToken token, HistoryFilter? filter = null)
    {
        var query = Sales.AsNoTracking().Where(s => s.CustomerOrder == null || s.CustomerOrder.Status == "Shipped" || s.CustomerOrder.Status == "Delivered");
        if (filter?.From is DateTime from) query = returnedOnly ? query.Where(s => s.Returns.Max(r => (DateTime?)r.CreatedUtc) >= from) : query.Where(s => s.CreatedUtc >= from);
        if (filter?.Until is DateTime until) query = returnedOnly ? query.Where(s => s.Returns.Max(r => (DateTime?)r.CreatedUtc) < until) : query.Where(s => s.CreatedUtc < until);
        if (returnedOnly) query = query.Where(s => s.Returns.Any());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(s => s.OrderNumber.Contains(term) ||
                (s.CustomerOrder != null && s.CustomerOrder.CustomerEmail.ToUpper().Contains(term)) ||
                s.Items.Any(i => i.Sku.ToUpper().Contains(term) || i.ProductName.ToUpper().Contains(term)));
        }
        var count = await query.CountAsync(token);
        System.Linq.Expressions.Expression<Func<Sale, DateTime>> date = returnedOnly
            ? s => s.Returns.Max(r => r.CreatedUtc) : s => s.CreatedUtc;
        var ordered = filter?.Descending == false ? query.OrderBy(date) : query.OrderByDescending(date);
        var rows = await ordered.ThenByDescending(s => s.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new(rows.Select(ReturnSale.From).ToArray(), page, pageSize, count);
    }

    public async Task<ReturnSale> RecordAsync(int id, int version, string reason, IReadOnlyList<ReturnItem> items,
        string actorId, string actorEmail, CancellationToken token)
    {
        var sale = await Sales.SingleOrDefaultAsync(s => s.Id == id, token)
            ?? throw new KeyNotFoundException("Sale not found.");
        if (sale.ReturnVersion != version) throw new StockConflictException();
        var quantities = new Dictionary<int, int>();
        foreach (var item in items)
            if (item is null || !quantities.TryAdd(item.SaleLineId, item.Quantity))
                throw new ArgumentException("Choose distinct sale lines.");

        var receipt = sale.RecordReturn(reason, quantities, actorEmail);
        await ApplyRefundAsync(sale, receipt, quantities, actorId, actorEmail, token);
        if (sale.CustomerOrder is { } order)
            db.CustomerNotifications.Add(new(order.CustomerId, sale.OrderNumber, "Refund recorded",
                $"USD {receipt.Amount:F2} recorded. Check My orders for payment details."));
        await SaveAsync(token);
        if (sale.CustomerOrder != null) await updates.NotifyAsync(sale.CustomerOrder.CustomerId);
        return ReturnSale.From(sale);
    }

    private async Task ApplyRefundAsync(Sale sale, SaleReturn receipt, IReadOnlyDictionary<int, int> quantities,
        string actorId, string actorEmail, CancellationToken token)
    {
        if (sale.CustomerOrder is { PaymentStatus: "Paid" } paid)
            db.TestRefunds.Add(new TestRefund { OrderId = paid.Id, Amount = receipt.Amount });
        var lines = sale.Items.Where(l => quantities.GetValueOrDefault(l.Id) > 0).ToArray();
        var ids = lines.Select(l => l.ProductId).ToArray();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, token);
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                throw new KeyNotFoundException($"Cannot restore missing product {line.Sku}.");
            var before = product.StockQuantity;
            if (quantities[line.Id] > int.MaxValue - before)
                throw new ArgumentException($"Return exceeds the stock limit for {line.Sku}.");
            product.AdjustStock(quantities[line.Id]);
            db.AuditEntries.Add(new AuditEntry("Product", product.Id, line.Sku, actorId, actorEmail,
                "Sales return restock", before.ToString(), product.StockQuantity.ToString()));
        }
        var refunded = sale.Returns.Sum(r => r.Amount);
        db.AuditEntries.Add(new AuditEntry("Sale", sale.Id, sale.OrderNumber, actorId, actorEmail,
            "Refund recorded", $"USD {refunded - receipt.Amount:F2}", $"USD {refunded:F2}"));
    }

    private async Task SaveAsync(CancellationToken token)
    {
        // One SaveChanges commits the receipt, sale version, inventory and audit entries together.
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { throw new StockConflictException(); }
    }
}
