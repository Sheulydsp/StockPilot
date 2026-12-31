using StockPilot.Application.Sales;
using StockPilot.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using StockPilot.Application.Products;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Notifications;
using StockPilot.Application.Common;

namespace StockPilot.Infrastructure.Persistence;

public sealed class SaleRepository(InventoryDbContext database, ICustomerUpdates? updates = null) : ISaleRepository
{
    public async Task AddAndSaveAsync(Sale sale, string actorId, string actorEmail, CancellationToken cancellationToken)
    {
        await database.Sales.AddAsync(sale, cancellationToken);
        foreach (var line in sale.Items.DistinctBy(l => l.ProductId))
        {
            var product = database.ChangeTracker.Entries<StockPilot.Domain.Products.Product>()
                .Single(entry => entry.Entity.Id == line.ProductId);
            var before = product.Property(item => item.StockQuantity).OriginalValue;
            database.AuditEntries.Add(new AuditEntry("Product", line.ProductId, $"{line.Sku} · {line.ProductName}",
                actorId, actorEmail, "Point-of-sale sale", before.ToString(), product.Entity.StockQuantity.ToString()));
        }
        // EF Core wraps the sale, stock changes, and audit entries in the same transaction.
        await SaveWithConcurrencyCheckAsync(cancellationToken);
    }

    public async Task AddCustomerOrderAndSaveAsync(Sale sale, CancellationToken cancellationToken)
    {
        await database.Sales.AddAsync(sale, cancellationToken);
        var order = sale.CustomerOrder!;
        var message = order.PaymentStatus == "Pending" ? "Stock reserved. Complete your Stripe test payment." : "We received your order.";
        database.CustomerNotifications.Add(new(order.CustomerId, sale.OrderNumber, "Order placed", message));
        database.EmailOutbox.Add(new EmailOutboxMessage(order.CustomerEmail,
            $"StockPilot order {sale.OrderNumber} received",
            $"Hi {order.RecipientName},\n\nYour order {sale.OrderNumber} was received. Total: {order.Total:C}. {message}"));
        foreach (var line in sale.Items.DistinctBy(l => l.ProductId))
        {
            var product = database.ChangeTracker.Entries<StockPilot.Domain.Products.Product>()
                .Single(entry => entry.Entity.Id == line.ProductId);
            var before = product.Property(item => item.StockQuantity).OriginalValue;
            database.AuditEntries.Add(new AuditEntry("Product", line.ProductId, $"{line.Sku} · {line.ProductName}",
                order.CustomerId, order.CustomerEmail, "Customer order", before.ToString(), product.Entity.StockQuantity.ToString()));
        }
        await SaveWithConcurrencyCheckAsync(cancellationToken);
        if (updates != null) await updates.NotifyAsync(order.CustomerId);
    }

    public async Task SaveOrderStatusChangeAsync(CustomerOrder order, string oldStatus, string actorId,
        string actorEmail, CancellationToken cancellationToken)
    {
        if (oldStatus == order.Status) return;
        var detail = order.Status switch
        {
            "Processing" => "The store is preparing your order.",
            "Delivered" => "The store marked your order as delivered.",
            "Shipped" when order.Courier != null => $"Shipped via {order.Courier}. Tracking number: {order.TrackingNumber}.",
            "Shipped" => "Your order is on its way.",
            "Cancelled" => "The store cancelled your order.",
            _ => "View details in My orders."
        };
        database.CustomerNotifications.Add(new(order.CustomerId, order.Sale.OrderNumber,
            $"Order {order.Status.ToLowerInvariant()}", detail));
        if (order.Status == "Cancelled")
        {
            if (order.PaymentStatus == "Paid")
                database.TestRefunds.Add(new TestRefund { OrderId = order.Id, Amount = order.Total });
            var productIds = order.Sale.Items.Select(item => item.ProductId).Distinct().ToArray();
            var products = await database.Products.Where(product => productIds.Contains(product.Id))
                .ToDictionaryAsync(product => product.Id, cancellationToken);
            foreach (var line in order.Sale.Items)
            {
                if (!products.TryGetValue(line.ProductId, out var product))
                    throw new InvalidOperationException($"Cannot restore stock because product {line.Sku} no longer exists.");

                var stockBefore = product.StockQuantity;
                product.AdjustStock(line.Quantity);
                database.AuditEntries.Add(new AuditEntry("Product", product.Id, $"{product.Sku} · {product.Name}",
                    actorId, actorEmail, "Order cancellation restock", stockBefore.ToString(), product.StockQuantity.ToString()));
            }
        }

        database.AuditEntries.Add(new AuditEntry("Order", order.Id, order.Sale.OrderNumber,
            actorId, actorEmail, "Status changed", oldStatus, order.Status));
        database.EmailOutbox.Add(new EmailOutboxMessage(order.CustomerEmail,
            $"StockPilot order {order.Sale.OrderNumber} update",
            $"Hi {order.RecipientName},\n\nYour order {order.Sale.OrderNumber} is now {order.Status}. {detail}"));
        await SaveWithConcurrencyCheckAsync(cancellationToken);
        if (updates != null) await updates.NotifyAsync(order.CustomerId);
    }

    public Task<PagedResult<CustomerOrder>> GetCustomerOrdersAsync(string customerId, int page, int pageSize,
        string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null) =>
        GetOrdersPageAsync(database.CustomerOrders.AsNoTracking().Where(order => order.CustomerId == customerId),
            page, pageSize, search, sortBy, descending, cancellationToken, filter);

    public Task<PagedResult<CustomerOrder>> GetAllCustomerOrdersAsync(int page, int pageSize, string? search,
        string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null) =>
        GetOrdersPageAsync(database.CustomerOrders.AsNoTracking(), page, pageSize, search, sortBy, descending, cancellationToken, filter);

    public Task<CustomerOrder?> GetCustomerOrderByIdAsync(int id, CancellationToken cancellationToken) =>
        WithSaleLines(database.CustomerOrders).SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => database.SaveChangesAsync(cancellationToken);

    private async Task SaveWithConcurrencyCheckAsync(
    CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
            when (ex.Entries.Any(entry => entry.Entity is Coupon))
        {
            throw new CouponConflictException();
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new StockConflictException();
        }
    }

    private static IQueryable<CustomerOrder> WithSaleLines(IQueryable<CustomerOrder> orders) => orders
        .Include(order => order.Sale).ThenInclude(sale => sale.Items);

    private static async Task<PagedResult<CustomerOrder>> GetOrdersPageAsync(IQueryable<CustomerOrder> query,
        int page, int pageSize, string? search, string sortBy, bool descending, CancellationToken cancellationToken, HistoryFilter? filter = null)
    {
        if (filter?.From is DateTime from) query = query.Where(o => o.CreatedUtc >= from);
        if (filter?.Until is DateTime until) query = query.Where(o => o.CreatedUtc < until);
        if (filter?.Status == "Active") query = query.Where(o => o.Status == "Placed" || o.Status == "Processing" || o.Status == "Shipped");
        else if (!string.IsNullOrEmpty(filter?.Status)) query = query.Where(o => o.Status == filter.Status);
        // Match Sale.Available before counting and paging, including partially inspected requests.
        if (filter?.Eligible == true)
            query = query.Where(o => (o.Status == "Shipped" || o.Status == "Delivered") &&
                o.Sale.Items.Any(l => l.Quantity - l.ReturnedQuantity > o.Sale.Requests
                    .Where(r => r.Status == "Pending" || r.Status == "Approved" || r.Status == "Received")
                    .SelectMany(r => r.Lines).Where(x => x.SaleLineId == l.Id)
                    .Sum(x => x.Received ?? x.Quantity)));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            if (term == "Active")
                query = query.Where(o => o.Status == "Placed" || o.Status == "Processing" || o.Status == "Shipped");
            else if (term == "Returns")
                query = query.Where(o => o.Sale.Requests.Any() || o.Status == "Shipped" || o.Status == "Delivered");
            else if (term == "Pending returns")
                query = query.Where(o => o.Sale.Requests.Any(r => r.Status == "Pending"));
            else
            {
                var text = term.ToUpperInvariant();
                query = query.Where(order => order.Sale.OrderNumber.Contains(text)
                    || order.CustomerEmail.ToUpper().Contains(text) || order.Status.ToUpper().Contains(text));
            }
        }

        var totalCount = await query.CountAsync(cancellationToken);
        IOrderedQueryable<CustomerOrder> ordered = (sortBy.ToLowerInvariant(), descending) switch
        {
            ("date", false) => query.OrderBy(order => order.CreatedUtc),
            ("date", true) => query.OrderByDescending(order => order.CreatedUtc),
            ("total", false) => query.OrderBy(order => order.Sale.Items.Sum(i => (double)i.UnitPrice * i.Quantity) + (double)order.ShippingFee),
            ("total", true) => query.OrderByDescending(order => order.Sale.Items.Sum(i => (double)i.UnitPrice * i.Quantity) + (double)order.ShippingFee),
            ("status", false) => query.OrderBy(order => order.Status),
            ("status", true) => query.OrderByDescending(order => order.Status),
            _ => query.OrderByDescending(order => order.CreatedUtc)
        };
        ordered = ordered.ThenBy(order => order.Id);
        var items = await WithSaleLines(ordered).Include(o => o.Refunds)
            .Include(o => o.Sale).ThenInclude(s => s.Returns)
            .Include(o => o.Sale).ThenInclude(s => s.Requests).ThenInclude(r => r.Lines).AsSplitQuery()
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return new PagedResult<CustomerOrder>(items, page, pageSize, totalCount);
    }
}
