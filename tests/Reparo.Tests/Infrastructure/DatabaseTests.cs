using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Reparo.Tests.Domain;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using static Reparo.Tests.Domain.ServiceOrderTests;

namespace Reparo.Tests.Infrastructure;

public class DatabaseTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> SaveAsync(ServiceOrder order)
    {
        await using var db = database.CreateContext();
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    }

    private static Task<ServiceOrder> LoadAsync(ReparoDbContext db, int id) => db.ServiceOrders
        .Include(o => o.Customer).Include(o => o.QuoteLines).Include(o => o.Payments).Include(o => o.History).Include(o => o.Tracking)
        .SingleAsync(o => o.Id == id, Ct);

    [Fact]
    public async Task A_delivered_order_round_trips_with_quote_payments_history_and_pin()
    {
        var order = OrderAt(OrderStatus.Delivered);
        var pin = order.IssueTrackingPin();
        var id = await SaveAsync(order);

        await using var db = database.CreateContext();
        var loaded = await LoadAsync(db, id);

        Assert.Equal(OrderStatus.Delivered, loaded.Status);
        Assert.Equal("88881234", loaded.Customer.Phone);
        Assert.Equal(16950m, loaded.Total);
        Assert.Equal(0m, loaded.Balance);
        Assert.Equal(6, loaded.History.Count);
        Assert.True(loaded.Tracking!.Verify(pin, T0));
        Assert.NotEmpty(loaded.RowVersion);
    }

    [Fact]
    public async Task Dates_come_back_marked_as_utc()
    {
        var id = await SaveAsync(NewOrder());

        await using var db = database.CreateContext();
        var loaded = await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct);

        Assert.Equal(DateTimeKind.Utc, loaded.CreatedAtUtc.Kind);
        Assert.Equal(T0, loaded.CreatedAtUtc);
    }

    [Fact]
    public async Task Editing_the_quote_in_two_places_gives_a_concurrency_error_instead_of_a_silent_change()
    {
        var id = await SaveAsync(OrderAt(OrderStatus.Diagnosing));

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var a = await LoadAsync(first, id);
        var b = await LoadAsync(second, id);

        a.AddQuoteLine(QuoteLineKind.Part, "Batería", 1, 30000m, T0.AddHours(5));
        await first.SaveChangesAsync(Ct);

        // Only inserts a QuoteLines row; the order row must still be updated so its RowVersion is checked.
        b.AddQuoteLine(QuoteLineKind.Part, "Pantalla", 1, 60000m, T0.AddHours(5));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task A_stale_row_version_from_a_form_is_detected()
    {
        var id = await SaveAsync(OrderAt(OrderStatus.Received));
        byte[] versionShownInForm;
        await using (var db = database.CreateContext())
            versionShownInForm = (await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct)).RowVersion;

        await using (var db = database.CreateContext())
        {
            (await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct)).Assign("u-tech", T0.AddHours(1));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext())
        {
            var order = await db.ServiceOrders.SingleAsync(o => o.Id == id, Ct);
            db.Entry(order).Property(o => o.RowVersion).OriginalValue = versionShownInForm;
            order.Assign("u-admin", T0.AddHours(2));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    public async Task Order_statuses_table_lists_every_status_in_order()
    {
        await using var db = database.CreateContext();
        var codes = await db.OrderStatuses.OrderBy(s => s.SortOrder).Select(s => s.Code).ToListAsync(Ct);
        Assert.Equal(Enum.GetValues<OrderStatus>(), codes);
    }

    // The database guards the rules even when code skips the domain (bulk updates, raw SQL).
    [Theory]
    [InlineData("UPDATE ServiceOrders SET Status = N'Bogus' WHERE Id = {0}")]
    [InlineData("UPDATE ServiceOrders SET DeliveredAtUtc = SYSUTCDATETIME() WHERE Id = {0}")]
    [InlineData("UPDATE ServiceOrders SET QuoteDecision = N'Pending' WHERE Id = {0}")]
    [InlineData("UPDATE ServiceOrders SET DiagnosisFee = -1 WHERE Id = {0}")]
    [InlineData("UPDATE ServiceOrders SET QuoteDecision = N'Approved', QuoteDecidedAtUtc = SYSUTCDATETIME(), QuoteDecisionChannel = N'Phone' WHERE Id = {0}")]
    [InlineData("UPDATE QuoteLines SET Quantity = 0 WHERE ServiceOrderId = {0}")]
    [InlineData("UPDATE QuoteLines SET UnitPrice = -5 WHERE ServiceOrderId = {0}")]
    [InlineData("UPDATE Payments SET Amount = 0 WHERE ServiceOrderId = {0}")]
    [InlineData("UPDATE Payments SET Method = N'Bitcoin' WHERE ServiceOrderId = {0}")]
    [InlineData("DELETE FROM ServiceOrders WHERE Id = {0}")]
    public async Task Database_rejects_rows_that_break_the_rules(string sql)
    {
        var order = OrderAt(OrderStatus.InRepair);
        order.AddPayment(PaymentKind.Deposit, PaymentMethod.Cash, 1000m, Tech, T0.AddDays(1));
        var id = await SaveAsync(order);

        await using var db = database.CreateContext();
        var ex = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(sql, [id], Ct));
        Assert.Equal(547, ex.Number); // constraint violation (CHECK or FOREIGN KEY)
    }
}
