using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Web.Data;

public class ReparoDbContext(DbContextOptions<ReparoDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<ServiceOrder> ServiceOrders => Set<ServiceOrder>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        // Enums as readable text in the database, not numbers.
        configuration.Properties<OrderStatus>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<QuoteDecision>().HaveConversion<string>().HaveMaxLength(20);
        configuration.Properties<QuoteLineKind>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Customer>(e =>
        {
            e.Property(c => c.Name).HasMaxLength(120);
            e.Property(c => c.Phone).HasMaxLength(20);
            e.Property(c => c.Email).HasMaxLength(254);
            e.HasIndex(c => c.Phone);
        });

        builder.Entity<ServiceOrder>(e =>
        {
            e.Ignore(o => o.Code);
            e.Property(o => o.DeviceType).HasMaxLength(60);
            e.Property(o => o.Brand).HasMaxLength(60);
            e.Property(o => o.Model).HasMaxLength(80);
            e.Property(o => o.SerialNumber).HasMaxLength(80);
            e.Property(o => o.ReportedFault).HasMaxLength(1000);
            e.Property(o => o.Accessories).HasMaxLength(300);
            e.Property(o => o.Diagnosis).HasMaxLength(2000);
            e.Property(o => o.QuoteDecidedBy).HasMaxLength(256);
            e.Property(o => o.AssignedTo).HasMaxLength(256);
            e.Property(o => o.RowVersion).IsRowVersion();

            e.HasOne(o => o.Customer).WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(o => o.QuoteLines).WithOne().HasForeignKey(l => l.ServiceOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(o => o.History).WithOne().HasForeignKey(h => h.ServiceOrderId).OnDelete(DeleteBehavior.Cascade);
            e.Navigation(o => o.QuoteLines).AutoInclude();

            e.HasIndex(o => o.Status);
            e.HasIndex(o => o.CreatedAtUtc);
        });

        builder.Entity<QuoteLine>(e =>
        {
            e.Property(l => l.Description).HasMaxLength(200);
            e.Property(l => l.UnitPrice).HasPrecision(18, 2);
        });

        builder.Entity<StatusChange>(e =>
        {
            e.Property(h => h.By).HasMaxLength(256);
            e.Property(h => h.Note).HasMaxLength(500);
        });
    }
}
