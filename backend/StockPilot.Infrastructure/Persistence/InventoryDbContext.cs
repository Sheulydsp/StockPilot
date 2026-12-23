using StockPilot.Domain.Customers;
using StockPilot.Domain.Finance;
using Microsoft.EntityFrameworkCore;
using StockPilot.Domain.Products;
using StockPilot.Domain.Sales;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Notifications;
using StockPilot.Domain.Purchasing;

namespace StockPilot.Infrastructure.Persistence;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<OperatingExpense> OperatingExpenses => Set<OperatingExpense>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<CustomerNotification> CustomerNotifications => Set<CustomerNotification>();
    public DbSet<ReturnNotificationRead> ReturnNotificationReads => Set<ReturnNotificationRead>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<ShippingRates> ShippingRates => Set<ShippingRates>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<TestRefund> TestRefunds => Set<TestRefund>();
    public DbSet<CustomerOrder> CustomerOrders => Set<CustomerOrder>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<EmailOutboxMessage> EmailOutbox => Set<EmailOutboxMessage>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();

    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public HashSet<string> RestockRecipients { get; } = [];

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var restocked = ChangeTracker.Entries<Product>()
            .Where(e => e.State == EntityState.Modified && e.Entity.IsActive && e.Entity.StockQuantity > 0
                && e.Property(p => p.StockQuantity).OriginalValue == 0)
            .ToDictionary(e => e.Entity.Id, e => e.Entity.Name);
        if (restocked.Count == 0) return await base.SaveChangesAsync(cancellationToken);

        var ids = restocked.Keys.ToArray();
        var subscribers = await WishlistItems.AsNoTracking().Where(w => ids.Contains(w.ProductId))
            .ToListAsync(cancellationToken);
        foreach (var row in subscribers)
            CustomerNotifications.Add(new CustomerNotification(row.CustomerId, "", "Back in stock",
                $"{restocked[row.ProductId]} is available again. Open your wishlist to add it to your cart."));

        var result = await base.SaveChangesAsync(cancellationToken);
        RestockRecipients.UnionWith(subscribers.Select(w => w.CustomerId));
        return result;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("inventory");
        var wish = modelBuilder.Entity<WishlistItem>();
        wish.HasKey(w => new { w.CustomerId, w.ProductId });
        wish.Property(w => w.CustomerId).HasMaxLength(450);
        wish.HasOne(w => w.Product).WithMany().HasForeignKey(w => w.ProductId);

        var expense = modelBuilder.Entity<OperatingExpense>();
        expense.Property(e => e.Amount).HasPrecision(18, 2);
        expense.Property(e => e.Description).HasMaxLength(160);
        expense.Property(e => e.Voided).IsConcurrencyToken();
        expense.HasIndex(e => e.Date);

        var product = modelBuilder.Entity<Product>();
        product.HasKey(item => item.Id);
        product.HasIndex(item => item.Sku).IsUnique();
        product.Property(item => item.Sku).HasMaxLength(32).IsRequired();
        product.Property(item => item.Name).HasMaxLength(120).IsRequired();
        product.Property(item => item.Description).HasMaxLength(500);
        product.Property(item => item.UnitPrice).HasPrecision(18, 2);
        product.Property(item => item.UnitCost).HasPrecision(18, 2);
        product.Property(item => item.StockVersion).IsConcurrencyToken();

        var category = modelBuilder.Entity<Category>();
        category.Property(c => c.Name).HasMaxLength(80);
        category.Property(c => c.NormalizedName).HasMaxLength(80);
        category.HasIndex(c => c.NormalizedName).IsUnique();
        product.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        product.HasIndex(p => new { p.CategoryId, p.UnitPrice });
        var photo = modelBuilder.Entity<ProductPhoto>();
        photo.HasKey(p => p.ProductId);
        photo.HasOne(p => p.Product).WithOne().HasForeignKey<ProductPhoto>(p => p.ProductId);

        var coupon = modelBuilder.Entity<Coupon>();
        coupon.HasKey(c => c.Code);
        coupon.Property(c => c.Code).HasMaxLength(32);
        coupon.Property(c => c.Minimum).HasPrecision(18, 2);
        coupon.Property(c => c.Value).HasPrecision(18, 2);
        coupon.Property(c => c.Uses).IsConcurrencyToken();
        coupon.Property(c => c.Active).IsConcurrencyToken();
        var sale = modelBuilder.Entity<Sale>();
        sale.Property(s => s.CouponCode).HasMaxLength(32);
        sale.Property(s => s.Discount).HasPrecision(18, 2);
        sale.HasKey(item => item.Id);
        sale.HasIndex(item => item.OrderNumber).IsUnique();
        sale.Property(item => item.OrderNumber).HasMaxLength(32).IsRequired();
        sale.HasMany(item => item.Items).WithOne().HasForeignKey(item => item.SaleId).OnDelete(DeleteBehavior.Cascade);
        sale.Property(item => item.CreatedUtc).IsRequired();
        sale.Ignore(item => item.Total);
        sale.Property(s => s.ReturnVersion).IsConcurrencyToken();
        sale.HasMany(s => s.Returns).WithOne().HasForeignKey(r => r.SaleId);
        var notification = modelBuilder.Entity<CustomerNotification>();
        notification.Property(n => n.CustomerId).HasMaxLength(450);
        notification.Property(n => n.OrderNumber).HasMaxLength(32);
        notification.HasIndex(n => new { n.CustomerId, n.Id });

        var read = modelBuilder.Entity<ReturnNotificationRead>();
        read.HasKey(x => new { x.AdminId, x.RequestId });
        read.Property(x => x.AdminId).HasMaxLength(450);
        read.HasOne<ReturnRequest>().WithMany().HasForeignKey(x => x.RequestId);
        var request = modelBuilder.Entity<ReturnRequest>();
        request.HasOne(r => r.Sale).WithMany(s => s.Requests).HasForeignKey(r => r.SaleId);
        request.Property(r => r.Status).HasMaxLength(24);
        request.Property(r => r.Reason).HasMaxLength(300);
        request.Property(r => r.RejectionReason).HasMaxLength(300);
        request.HasIndex(r => new { r.Status, r.CreatedUtc });
        request.HasOne(r => r.Receipt).WithOne().HasForeignKey<ReturnRequest>(r => r.SaleReturnId)
            .OnDelete(DeleteBehavior.Restrict);
        var requestedLine = modelBuilder.Entity<RequestedLine>();
        requestedLine.ToTable("ReturnRequestLines");
        requestedLine.HasKey(l => new { l.ReturnRequestId, l.SaleLineId });
        requestedLine.HasOne<ReturnRequest>().WithMany(r => r.Lines).HasForeignKey(l => l.ReturnRequestId);
        requestedLine.HasOne<SaleLine>().WithMany().HasForeignKey(l => l.SaleLineId).OnDelete(DeleteBehavior.Restrict);
        var receipt = modelBuilder.Entity<SaleReturn>();
        receipt.ToTable("SaleReturns");
        receipt.Property(r => r.Reason).HasMaxLength(300);
        receipt.Property(r => r.ActorEmail).HasMaxLength(254);
        receipt.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.SaleReturnId);
        receipt.Ignore(r => r.Amount);
        var returned = modelBuilder.Entity<ReturnLine>();
        returned.ToTable("ReturnLines");
        returned.Property(l => l.UnitPrice).HasPrecision(18, 2);
        returned.HasOne<SaleLine>().WithMany().HasForeignKey(l => l.SaleLineId).OnDelete(DeleteBehavior.Restrict);
        returned.HasIndex(l => new { l.SaleReturnId, l.SaleLineId }).IsUnique();
        sale.HasOne(item => item.CustomerOrder).WithOne(item => item.Sale)
            .HasForeignKey<CustomerOrder>(item => item.SaleId).OnDelete(DeleteBehavior.Cascade);

        var saleLine = modelBuilder.Entity<SaleLine>();
        saleLine.HasKey(item => item.Id);
        saleLine.Property(item => item.Sku).HasMaxLength(32).IsRequired();
        saleLine.Property(item => item.ProductName).HasMaxLength(120).IsRequired();
        saleLine.Property(item => item.UnitCost).HasPrecision(18, 2).IsConcurrencyToken();
        saleLine.Property(item => item.UnitPrice).HasPrecision(18, 2);

        var rates = modelBuilder.Entity<ShippingRates>();
        rates.Property(r => r.Standard).HasPrecision(18,2);
        rates.Property(r => r.Express).HasPrecision(18,2);
        rates.Property(r => r.FreeFrom).HasPrecision(18,2);
        rates.HasData(new ShippingRates());
        var order = modelBuilder.Entity<CustomerOrder>();
        order.Property(o => o.ShippingMethod).HasMaxLength(16);
        order.Property(o => o.ShippingFee).HasPrecision(18,2);
        order.Property(o => o.Courier).HasMaxLength(80);
        order.Property(o => o.TrackingNumber).HasMaxLength(100);
        order.Ignore(o => o.Total);
        order.HasKey(item => item.Id);
        order.HasIndex(item => item.SaleId).IsUnique();
        order.HasIndex(item => item.CustomerId);
        order.HasIndex(o => new { o.CustomerId, o.CreatedUtc, o.Id });
        order.HasIndex(o => new { o.CreatedUtc, o.Id });
        request.HasIndex(r => new { r.CreatedUtc, r.Id });
        order.Property(item => item.CustomerId).HasMaxLength(450).IsRequired();
        order.Property(item => item.CustomerEmail).HasMaxLength(254).IsRequired();
        order.Property(item => item.RecipientName).HasMaxLength(120).IsRequired();
        order.Property(item => item.AddressLine).HasMaxLength(240).IsRequired();
        order.Property(item => item.City).HasMaxLength(100).IsRequired();
        order.Property(item => item.PostalCode).HasMaxLength(20).IsRequired();
        order.Property(item => item.Status).HasMaxLength(24).IsRequired();
        order.Property(item => item.StatusVersion).IsConcurrencyToken();
        order.Property(item => item.CreatedUtc).IsRequired();

        order.HasIndex(o => o.SessionId).IsUnique();
        order.HasIndex(o => o.PaymentIntent).IsUnique();
        order.HasIndex(o => new { o.PaymentStatus, o.CreatedUtc });
        var refund = modelBuilder.Entity<TestRefund>();
        refund.HasOne(r => r.Order).WithMany(o => o.Refunds).HasForeignKey(r => r.OrderId);
        refund.Property(r => r.Amount).HasPrecision(18, 2);
        refund.Property(r => r.NextAttemptUtc).IsConcurrencyToken();
        refund.HasIndex(r => new { r.State, r.NextAttemptUtc });
        refund.HasIndex(r => r.ProviderId).IsUnique();

        var audit = modelBuilder.Entity<AuditEntry>();
        audit.HasKey(item => item.Id);
        audit.HasIndex(item => item.OccurredUtc);
        audit.Property(item => item.EntityType).HasMaxLength(32).IsRequired();
        audit.Property(item => item.EntityLabel).HasMaxLength(160).IsRequired();
        audit.Property(item => item.ActorId).HasMaxLength(450).IsRequired();
        audit.Property(item => item.ActorEmail).HasMaxLength(254).IsRequired();
        audit.Property(item => item.Action).HasMaxLength(40).IsRequired();
        audit.Property(item => item.OldValue).HasMaxLength(300).IsRequired();
        audit.Property(item => item.NewValue).HasMaxLength(300).IsRequired();
        audit.Property(item => item.OccurredUtc).IsRequired();

        var email = modelBuilder.Entity<EmailOutboxMessage>();
        email.HasKey(item => item.Id);
        email.HasIndex(item => new { item.Status, item.NextAttemptUtc });
        email.Property(item => item.Recipient).HasMaxLength(254).IsRequired();
        email.Property(item => item.Subject).HasMaxLength(200).IsRequired();
        email.Property(item => item.Body).HasMaxLength(4000).IsRequired();
        email.Property(item => item.Status).HasMaxLength(16).IsRequired();
        email.Property(item => item.LastError).HasMaxLength(500);
        email.Property(item => item.CreatedUtc).IsRequired();
        email.Property(item => item.NextAttemptUtc).IsRequired();

        var supplier = modelBuilder.Entity<Supplier>();
        supplier.HasKey(item => item.Id);
        supplier.HasIndex(item => item.Name).IsUnique();
        supplier.Property(item => item.Name).HasMaxLength(120).IsRequired();
        supplier.Property(item => item.Email).HasMaxLength(254);
        supplier.Property(item => item.Phone).HasMaxLength(40);
        supplier.Property(item => item.CreatedUtc).IsRequired();

        var purchaseOrder = modelBuilder.Entity<PurchaseOrder>();
        purchaseOrder.HasKey(item => item.Id);
        purchaseOrder.HasIndex(item => item.OrderNumber).IsUnique();
        purchaseOrder.HasIndex(item => item.CreatedUtc);
        purchaseOrder.Property(item => item.OrderNumber).HasMaxLength(32).IsRequired();
        purchaseOrder.Property(item => item.SupplierName).HasMaxLength(120).IsRequired();
        purchaseOrder.Property(item => item.CreatedByEmail).HasMaxLength(254).IsRequired();
        purchaseOrder.Property(item => item.Status).HasMaxLength(24).IsRequired();
        purchaseOrder.Property(item => item.Version).IsConcurrencyToken();
        purchaseOrder.HasOne<Supplier>().WithMany().HasForeignKey(item => item.SupplierId).OnDelete(DeleteBehavior.Restrict);
        purchaseOrder.HasMany(item => item.Lines).WithOne().HasForeignKey(item => item.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);

        var purchaseOrderLine = modelBuilder.Entity<PurchaseOrderLine>();
        purchaseOrderLine.HasKey(item => item.Id);
        purchaseOrderLine.Property(item => item.Sku).HasMaxLength(32).IsRequired();
        purchaseOrderLine.Property(item => item.ProductName).HasMaxLength(120).IsRequired();
        purchaseOrderLine.Property(item => item.UnitCost).HasPrecision(18, 2);
    }
}
