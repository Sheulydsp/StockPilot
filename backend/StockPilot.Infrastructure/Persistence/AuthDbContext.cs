using StockPilot.Domain.Audit;
using StockPilot.Domain.Customers;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace StockPilot.Infrastructure.Persistence;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<IdentityUser, IdentityRole, string>(options)
{
    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public void RecordAccess(string action, string actor, string account, string detail)
    {
        SecurityEvents.Add(new SecurityEvent { Action=action, Actor=actor, Account=account, Detail=detail });
    }

    public DbSet<DeliveryAddress> DeliveryAddresses => Set<DeliveryAddress>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("auth");
        builder.Entity<SecurityEvent>().HasIndex(e => e.OccurredUtc);
        var user = builder.Entity<IdentityUser>();
        user.Property<string>("FullName").HasMaxLength(120);
        user.Property<DateTime?>("RegisteredUtc");
        user.Property<Guid?>("DefaultAddressId");
        var address = builder.Entity<DeliveryAddress>();
        address.HasOne<IdentityUser>().WithMany().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Cascade);
        address.Property(a => a.Label).HasMaxLength(40);
        address.Property(a => a.RecipientName).HasMaxLength(120);
        address.Property(a => a.AddressLine).HasMaxLength(240);
        address.Property(a => a.City).HasMaxLength(100);
        address.Property(a => a.PostalCode).HasMaxLength(20);
    }
}
