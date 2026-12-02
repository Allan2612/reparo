using Microsoft.EntityFrameworkCore;
using Reparo.Tests.Domain;
using Reparo.Web.Data;

namespace Reparo.Tests.Infrastructure;

/// <summary>
/// A throwaway SQL Server database, created from the real migrations and dropped at the end, with the staff
/// users the domain test helpers act as. Server comes from REPARO_TEST_DB (CI sets it); by default the local
/// SQL Server Express.
/// </summary>
public sealed class TestDatabase : IAsyncLifetime
{
    private const string LocalServer = @"Server=.\SQLEXPRESS;Integrated Security=true;TrustServerCertificate=true";

    public string ConnectionString { get; } =
        $"{Environment.GetEnvironmentVariable("REPARO_TEST_DB") ?? LocalServer};Database=ReparoTest_{Guid.NewGuid():N}";

    public ReparoDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ReparoDbContext>().UseSqlServer(ConnectionString).Options);

    public async ValueTask InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        foreach (var actor in new[] { ServiceOrderTests.Reception, ServiceOrderTests.Tech, new("u-admin", "Admin") })
            db.Users.Add(new StaffUser { Id = actor.UserId, UserName = actor.UserId, FullName = actor.Name });
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }
}
