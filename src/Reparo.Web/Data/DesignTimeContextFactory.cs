using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Reparo.Web.Data;

/// <summary>
/// Used only by the EF Core tools (migrations, the migrations bundle in deploy/publish.ps1), so they do not
/// have to start the whole app. The bundle receives the real connection string with --connection; the
/// default here is the local development database.
/// </summary>
public sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<ReparoDbContext>
{
    public ReparoDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<ReparoDbContext>()
        .UseSqlServer(Environment.GetEnvironmentVariable("REPARO_DESIGN_DB")
            ?? @"Server=.\SQLEXPRESS;Database=Reparo;Integrated Security=true;TrustServerCertificate=true")
        .Options);
}
