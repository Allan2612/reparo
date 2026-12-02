using Microsoft.EntityFrameworkCore;
using Reparo.Tests.Domain;
using Reparo.Web.Domain;

namespace Reparo.Tests.Infrastructure;

public class DatabaseTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_order_round_trips_with_its_quote_history_and_totals()
    {
        int id;
        await using (var db = database.CreateContext())
        {
            var order = ServiceOrderTests.OrderAt(OrderStatus.InRepair);
            db.ServiceOrders.Add(order);
            await db.SaveChangesAsync(Ct);
            id = order.Id;
        }

        await using (var db = database.CreateContext())
        {
            var order = await db.ServiceOrders
                .Include(o => o.Customer)
                .Include(o => o.History)
                .SingleAsync(o => o.Id == id, Ct);

            Assert.Equal(OrderStatus.InRepair, order.Status);
            Assert.Equal(QuoteDecision.Approved, order.QuoteDecision);
            Assert.Equal("88881234", order.Customer.Phone);
            Assert.Equal(15000m, order.Subtotal);
            Assert.Equal(16950m, order.Total);
            Assert.Equal(4, order.History.Count);
            Assert.NotEmpty(order.RowVersion);
        }
    }

    [Fact]
    public async Task Two_people_editing_the_same_order_get_a_concurrency_error_instead_of_overwriting()
    {
        int id;
        await using (var db = database.CreateContext())
        {
            var order = ServiceOrderTests.OrderAt(OrderStatus.Received);
            db.ServiceOrders.Add(order);
            await db.SaveChangesAsync(Ct);
            id = order.Id;
        }

        await using var first = database.CreateContext();
        await using var second = database.CreateContext();
        var a = await first.ServiceOrders.SingleAsync(o => o.Id == id, Ct);
        var b = await second.ServiceOrders.SingleAsync(o => o.Id == id, Ct);

        a.Assign("tecnico1");
        await first.SaveChangesAsync(Ct);

        b.Assign("tecnico2");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }
}
