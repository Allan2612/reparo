using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using static Reparo.Tests.Domain.ServiceOrderTests;

namespace Reparo.Tests.Infrastructure;

/// <summary>The per-order attempt limit of the public lookup, against the real database.</summary>
public class TrackingGateTests(TestDatabase database) : IClassFixture<TestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> OrderWithPinAsync()
    {
        var order = NewOrder();
        order.IssueTrackingPin();
        await using var db = database.CreateContext();
        db.ServiceOrders.Add(order);
        await db.SaveChangesAsync(Ct);
        return order.Id;
    }

    private async Task<TrackingAccess> ReadAsync(int id)
    {
        await using var db = database.CreateContext();
        return await db.TrackingAccesses.AsNoTracking().SingleAsync(t => t.ServiceOrderId == id, Ct);
    }

    /// <summary>One wrong attempt, the way the lookup page does it.</summary>
    private async Task<bool> WrongAttemptAsync(int id, DateTime now)
    {
        await using var db = database.CreateContext();
        var gate = new TrackingGate(db);
        if (!await gate.TryTakeAttemptAsync(id, now, Ct)) return false;
        await gate.LockIfExhaustedAsync(id, now, Ct);
        return true;
    }

    [Fact]
    public async Task Five_wrong_attempts_lock_the_lookup_for_a_day()
    {
        var id = await OrderWithPinAsync();

        for (var i = 0; i < TrackingAccess.MaxFailures; i++) Assert.True(await WrongAttemptAsync(id, T0));

        var locked = await ReadAsync(id);
        Assert.Equal(T0 + TrackingAccess.LockTime, locked.LockedUntilUtc);
        Assert.False(await WrongAttemptAsync(id, T0.AddHours(23)));
        Assert.True(await WrongAttemptAsync(id, T0.AddDays(1).AddMinutes(1))); // the lock expired
    }

    [Fact]
    public async Task The_right_pin_starts_the_count_again()
    {
        var id = await OrderWithPinAsync();
        for (var i = 0; i < TrackingAccess.MaxFailures - 1; i++) await WrongAttemptAsync(id, T0);

        await using (var db = database.CreateContext())
        {
            var gate = new TrackingGate(db);
            Assert.True(await gate.TryTakeAttemptAsync(id, T0, Ct));
            await gate.ResetAsync(id, Ct);
        }

        Assert.Equal(0, (await ReadAsync(id)).FailedAttempts);
    }

    [Fact]
    public async Task Parallel_guesses_cannot_get_past_the_limit()
    {
        var id = await OrderWithPinAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => WrongAttemptAsync(id, T0))));

        Assert.Equal(TrackingAccess.MaxFailures, results.Count(allowed => allowed));
        Assert.NotNull((await ReadAsync(id)).LockedUntilUtc);
    }
}
