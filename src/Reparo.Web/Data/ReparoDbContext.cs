using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Reparo.Web.Domain;

namespace Reparo.Web.Data;

public class ReparoDbContext(DbContextOptions<ReparoDbContext> options)
    : IdentityDbContext<StaffUser, IdentityRole, string>(options), IDataProtectionKeyContext
{
    /// <summary>Sign-in keys, when DataProtection:Store is "Database" (shared hosting without a user profile).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();
    public DbSet<QuoteLine> QuoteLines => Set<QuoteLine>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<StatusChange> StatusChanges => Set<StatusChange>();
    public DbSet<TrackingAccess> TrackingAccesses => Set<TrackingAccess>();
    public DbSet<OrderStatusInfo> OrderStatuses => Set<OrderStatusInfo>();
    public DbSet<OrderBalance> OrderBalances => Set<OrderBalance>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        // Enums as readable text in the database, not numbers.
        configuration.Properties<OrderStatus>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<QuoteDecision>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<DecisionChannel>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<QuoteLineKind>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<PaymentKind>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(20);

        // Everything is stored in UTC; mark it as such when reading, or conversions to local time go wrong.
        configuration.Properties<DateTime>().HaveConversion<UtcConverter>();
        configuration.Properties<DateTime?>().HaveConversion<UtcConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<StaffUser>(e => e.Property(u => u.FullName).HasMaxLength(120));

        builder.Entity<OrderStatusInfo>(e =>
        {
            e.ToTable("OrderStatuses");
            e.HasKey(s => s.Code);
            e.Property(s => s.Name).HasMaxLength(40);
            e.HasData(OrderStatusInfo.All());
        });

        builder.Entity<Customer>(e =>
        {
            e.ToTable("Customers");
            e.Property(c => c.Name).HasMaxLength(120);
            e.Property(c => c.Phone).HasMaxLength(20);
            e.Property(c => c.Email).HasMaxLength(254);
            e.HasIndex(c => c.Phone);
        });

        builder.Entity<ServiceOrder>(e =>
        {
            e.ToTable("ServiceOrders", t =>
            {
                t.HasCheckConstraint("CK_ServiceOrders_DiagnosisFee", "[DiagnosisFee] >= 0");
                t.HasCheckConstraint("CK_ServiceOrders_TaxRate", "[TaxRate] >= 0 AND [TaxRate] < 1");
                t.HasCheckConstraint("CK_ServiceOrders_Delivered",
                    "([Status] = N'Delivered' AND [DeliveredAtUtc] IS NOT NULL AND [WarrantyDays] IS NOT NULL)"
                    + " OR ([Status] <> N'Delivered' AND [DeliveredAtUtc] IS NULL AND [WarrantyDays] IS NULL)");
                t.HasCheckConstraint("CK_ServiceOrders_Decision",
                    "([QuoteDecision] = N'Pending' AND [QuoteDecidedAtUtc] IS NULL AND [QuoteDecisionChannel] IS NULL)"
                    + " OR ([QuoteDecision] <> N'Pending' AND [QuoteDecidedAtUtc] IS NOT NULL AND [QuoteDecisionChannel] IS NOT NULL)");
                t.HasCheckConstraint("CK_ServiceOrders_DecisionBy",
                    "([QuoteDecisionChannel] = N'Phone' AND [QuoteDecidedById] IS NOT NULL)"
                    + " OR (([QuoteDecisionChannel] IS NULL OR [QuoteDecisionChannel] = N'Web') AND [QuoteDecidedById] IS NULL)");
                t.HasCheckConstraint("CK_ServiceOrders_QuoteDecision", InList("QuoteDecision", Enum.GetNames<QuoteDecision>()));
                t.HasCheckConstraint("CK_ServiceOrders_Channel", InList("QuoteDecisionChannel", Enum.GetNames<DecisionChannel>()));
            });
            e.Ignore(o => o.Code);
            e.Property(o => o.DeviceType).HasMaxLength(60);
            e.Property(o => o.Brand).HasMaxLength(60);
            e.Property(o => o.Model).HasMaxLength(80);
            e.Property(o => o.SerialNumber).HasMaxLength(80);
            e.Property(o => o.ReportedFault).HasMaxLength(1000);
            e.Property(o => o.Accessories).HasMaxLength(300);
            e.Property(o => o.Diagnosis).HasMaxLength(2000);
            e.Property(o => o.DiagnosisFee).HasPrecision(18, 2);
            e.Property(o => o.TaxRate).HasPrecision(5, 4);
            e.Property(o => o.RowVersion).IsRowVersion();

            e.HasOne<OrderStatusInfo>().WithMany().HasForeignKey(o => o.Status).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(o => o.AssignedToId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(o => o.QuoteDecidedById).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ServiceOrder>().WithMany().HasForeignKey(o => o.ParentOrderId).OnDelete(DeleteBehavior.Restrict);

            e.HasMany(o => o.QuoteLines).WithOne().HasForeignKey(l => l.ServiceOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(o => o.Payments).WithOne().HasForeignKey(p => p.ServiceOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(o => o.History).WithOne().HasForeignKey(h => h.ServiceOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(o => o.Tracking).WithOne().HasForeignKey<TrackingAccess>(t => t.ServiceOrderId).OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(o => new { o.Status, o.CreatedAtUtc });
            e.HasIndex(o => o.SerialNumber);
            e.HasIndex(o => o.CreatedAtUtc);
        });

        builder.Entity<QuoteLine>(e =>
        {
            e.ToTable("QuoteLines", t =>
            {
                t.HasCheckConstraint("CK_QuoteLines_Quantity", $"[Quantity] BETWEEN 1 AND {QuoteLine.MaxQuantity}");
                t.HasCheckConstraint("CK_QuoteLines_UnitPrice", "[UnitPrice] >= 0");
                t.HasCheckConstraint("CK_QuoteLines_Kind", InList("Kind", Enum.GetNames<QuoteLineKind>()));
            });
            e.Property(l => l.Description).HasMaxLength(200);
            e.Property(l => l.UnitPrice).HasPrecision(18, 2);
        });

        builder.Entity<Payment>(e =>
        {
            e.ToTable("Payments", t =>
            {
                t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
                t.HasCheckConstraint("CK_Payments_Kind", InList("Kind", Enum.GetNames<PaymentKind>()));
                t.HasCheckConstraint("CK_Payments_Method", InList("Method", Enum.GetNames<PaymentMethod>()));
            });
            e.Property(p => p.Amount).HasPrecision(18, 2);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(p => p.ReceivedById).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(p => p.AtUtc);
        });

        builder.Entity<StatusChange>(e =>
        {
            e.ToTable("StatusChanges");
            e.Property(h => h.ByName).HasMaxLength(120);
            e.Property(h => h.Note).HasMaxLength(500);
            e.HasOne<StaffUser>().WithMany().HasForeignKey(h => h.ById).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(h => new { h.ServiceOrderId, h.AtUtc });
        });

        builder.Entity<OrderBalance>(e =>
        {
            e.ToView("v_OrderBalances").HasNoKey();
            e.Property(b => b.AmountDue).HasPrecision(18, 2);
            e.Property(b => b.Paid).HasPrecision(18, 2);
            e.Property(b => b.Balance).HasPrecision(18, 2);
        });

        builder.Entity<TrackingAccess>(e =>
        {
            e.ToTable("TrackingAccesses");
            e.HasKey(t => t.ServiceOrderId);
            e.Property(t => t.PinSalt).HasMaxLength(16);
            e.Property(t => t.PinHash).HasMaxLength(32);
        });
    }

    private static string InList(string column, string[] values) =>
        $"[{column}] IN ({string.Join(", ", values.Select(v => $"N'{v}'"))})";

    public sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
