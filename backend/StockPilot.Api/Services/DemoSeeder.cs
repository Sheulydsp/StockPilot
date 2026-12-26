using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StockPilot.Api.Controllers;
using StockPilot.Domain.Audit;
using StockPilot.Domain.Finance;
using StockPilot.Domain.Products;
using StockPilot.Domain.Purchasing;
using StockPilot.Domain.Sales;
using StockPilot.Infrastructure.Persistence;

namespace StockPilot.Api.Services;

internal static class DemoSeeder
{
    private const string Staff = "manager@example.com";
    private static readonly (string Category, string Prefix, string[] Names, decimal[] Prices)[] Catalog =
    [
        ("Coffee", "COF", ["House Blend", "Espresso Roast", "Colombian Decaf", "Kenya AA", "Ethiopian Sidamo"], [16, 18, 17, 22, 21]),
        ("Tea", "TEA", ["Earl Grey", "Jasmine Green", "Masala Chai", "Mint Infusion", "Ceremonial Matcha"], [9, 12, 11, 8, 25]),
        ("Brewers", "BRW", ["French Press", "Pour Over Kit", "Cold Brew Pot", "Moka Pot", "Glass Dripper"], [42, 54, 38, 49, 28]),
        ("Drinkware", "MUG", ["Travel Tumbler", "Ceramic Latte Cup", "Espresso Duo", "Glass Tea Mug", "Thermal Flask"], [29, 18, 24, 16, 39]),
        ("Accessories", "ACC", ["Hand Grinder", "Milk Frother", "Digital Scale", "Coffee Scoop", "Steel Pitcher"], [65, 22, 45, 12, 25]),
        ("Syrups", "SYR", ["Vanilla", "Salted Caramel", "Hazelnut", "Gingerbread", "Maple"], [12, 14, 13, 15, 16])
    ];

    public static async Task SeedAsync(InventoryDbContext db)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Products.AnyAsync()) return;
        await using var auth = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>()
            .UseNpgsql(db.Database.GetDbConnection()).Options);
        await auth.Database.UseTransactionAsync(transaction.GetDbTransaction());
        var now = DateTime.UtcNow;
        var customers = await Customers(auth, now.AddDays(-65));
        var products = new List<Product>();
        foreach (var (category, prefix, names, prices) in Catalog)
        {
            var group = new Category(category);
            for (int i = 0; i < names.Length; i++)
            {
                var product = new Product($"{prefix}-{i+1:000}", names[i], prices[i], 50, 8);
                product.SetCatalog(group, null);
                product.SetUnitCost(decimal.Round(prices[i] * (0.42m + i * 0.04m), 2));
                db.Products.Add(product).Property(p => p.CreatedUtc).CurrentValue = now.AddDays(-65);
                products.Add(product);
            }
        }

        string[] namesOfSuppliers = ["Nordic Roasters", "Willow Tea House", "Harbour Ceramics", "Brew Works", "Maple Pantry"];
        var suppliers = namesOfSuppliers.Select((name, i) => new Supplier(name, $"supply{i+1}@example.com", null)).ToArray();
        foreach (var supplier in suppliers)
            db.Suppliers.Add(supplier).Property(s => s.CreatedUtc).CurrentValue = now.AddDays(-65);
        await db.SaveChangesAsync();

        await Purchases(db, products, suppliers, now);
        await Sales(db, products, customers, now);
        for (int i = 0; i < 8; i++)
            db.OperatingExpenses.Add(new OperatingExpense(DateOnly.FromDateTime(now.AddDays(-7*i)),
                "Weekly packaging and delivery", 95 + i * 3, Staff));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    private static async Task<IdentityUser[]> Customers(AuthDbContext auth, DateTime registered)
    {
        var role = await auth.Roles.SingleAsync(r => r.Name == StockPilotRoles.Customer);
        string[] first = ["Maya", "Alex", "Noah", "Ava", "Sam"];
        string[] last = ["Lind", "Chen", "Ali", "Roy", "Silva"];
        var customers = new List<IdentityUser>();
        foreach (var given in first)
        foreach (var family in last)
        {
            var email = $"{given}.{family}@example.com".ToLowerInvariant();
            var user = new IdentityUser(email) { Email = email, NormalizedEmail = email.ToUpperInvariant(),
                NormalizedUserName = email.ToUpperInvariant(), EmailConfirmed = true };
            var entry = auth.Users.Add(user);
            entry.Property("FullName").CurrentValue = $"{given} {family}";
            entry.Property("RegisteredUtc").CurrentValue = registered;
            auth.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = role.Id });
            customers.Add(user);
        }
        await auth.SaveChangesAsync();
        return customers.ToArray();
    }

    private static async Task Purchases(InventoryDbContext db, List<Product> products, Supplier[] suppliers, DateTime now)
    {
        for (int i = 0; i < products.Count; i++)
        {
            var p = products[i];
            var supplier = suppliers[i % suppliers.Length];
            var line = new PurchaseOrderLine(p.Id, p.Sku, p.Name, 20 + i, p.UnitCost!.Value);
            var order = new PurchaseOrder(supplier.Id, supplier.Name, Staff, [line]);
            var date = now.AddDays(i - 30).AddHours(1);
            var entry = db.PurchaseOrders.Add(order);
            entry.Property(o => o.CreatedUtc).CurrentValue = date;
            entry.Property(o => o.OrderNumber).CurrentValue = $"PO-{date:yyyyMMddHHmmss}-{i:000000}";
            await db.SaveChangesAsync();
            if (i >= 26) continue;
            var received = i < 21 ? line.OrderedQuantity : 10;
            order.Receive(new Dictionary<int, int> { [line.Id] = received });
            p.AdjustStock(received);
        }
    }

    private static async Task Sales(InventoryDbContext db, List<Product> products, IdentityUser[] customers, DateTime now)
    {
        var random = new Random(42);
        var sales = new List<Sale>();
        for (int i = 0; i < 150; i++)
        {
            var date = now.AddHours(-9 * (149 - i)).AddMinutes(-random.Next(60));
            var p = products[random.Next(products.Count)];
            int quantity = random.Next(1, 5);
            var sale = new Sale([new SaleLine(p.Id, p.Sku, p.Name, quantity, p.UnitPrice, p.UnitCost)]);
            var entry = db.Sales.Add(sale);
            entry.Property(s => s.CreatedUtc).CurrentValue = date;
            entry.Property(s => s.OrderNumber).CurrentValue = $"SP-{date:yyyyMMddHHmmss}-{i:000000}";
            if (i % 4 != 0)
            {
                var customer = customers[i % customers.Length];
                var email = customer.Email!;
                var order = sale.PlaceForCustomer(customer.Id, email, email.Split('@')[0].Replace('.', ' '),
                    "12 Sample Lane", "Portland", "97201");
                db.CustomerOrders.Add(order).Property(o => o.CreatedUtc).CurrentValue = date;
                if (i < 147) order.UpdateStatus("Processing");
                if (i < 142) order.UpdateStatus("Shipped", "Demo Express", $"DEMO{i:0000}");
                if (i < 133) order.UpdateStatus("Delivered");
            }
            p.AdjustStock(-quantity);
            sales.Add(sale);
        }
        await db.SaveChangesAsync();

        foreach (var sale in sales.TakeLast(6))
        {
            var activity = new AuditEntry("Sale", sale.Id, sale.OrderNumber, "demo", Staff, "Sale created", "", sale.OrderNumber);
            db.AuditEntries.Add(activity).Property(a => a.OccurredUtc).CurrentValue = sale.CreatedUtc;
        }

        for (int i = 0; i < 12; i++)
        {
            var sale = sales[5 + 12 * i];
            var line = sale.Items.Single();
            var request = sale.RequestReturn(i % 2 == 0 ? "Ordered an extra item" : "Changed my mind",
                new Dictionary<int, int> { [line.Id] = 1 });
            var date = sale.CreatedUtc.AddDays(3);
            db.ReturnRequests.Add(request).Property(r => r.CreatedUtc).CurrentValue = date;
            if (i < 10)
            {
                sale.ChangeRequest(request, "Approved", null, null);
                sale.ChangeRequest(request, "Received", null, new Dictionary<int, Inspection> { [line.Id] = new(1, 1) });
                var receipt = sale.RefundRequest(request, Staff);
                db.Entry(receipt).Property(r => r.CreatedUtc).CurrentValue = date.AddDays(1);
                products.Single(p => p.Id == line.ProductId).AdjustStock(1);
            }
            db.Entry(request).Property(r => r.UpdatedUtc).CurrentValue = i < 10 ? date.AddDays(1) : date;
        }
        foreach (var p in products.TakeLast(4))
            p.UpdateDetails(p.Sku, p.Name, p.Description, p.UnitPrice, p.StockQuantity + 3);
    }
}
