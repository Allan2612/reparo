using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Web.Data;

/// <summary>
/// Counts public lookup attempts per order in the database, atomically. Every attempt takes a slot with one
/// UPDATE before the PIN is compared; when the order already used its 5 slots, the UPDATE matches no row and
/// the attempt is refused. Parallel requests cannot all read "0 failures" and slip past the lock.
/// </summary>
public sealed class TrackingGate(ReparoDbContext db)
{
    /// <summary>Takes one attempt slot. False when the lookup of this order is locked or out of attempts.</summary>
    public async Task<bool> TryTakeAttemptAsync(int orderId, DateTime nowUtc, CancellationToken ct) =>
        await db.TrackingAccesses
            .Where(t => t.ServiceOrderId == orderId
                && (t.LockedUntilUtc == null || t.LockedUntilUtc <= nowUtc)
                && t.FailedAttempts < TrackingAccess.MaxFailures)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FailedAttempts, t => t.FailedAttempts + 1), ct) == 1;

    /// <summary>The right PIN: the attempts start again from zero.</summary>
    public Task ResetAsync(int orderId, CancellationToken ct) =>
        db.TrackingAccesses
            .Where(t => t.ServiceOrderId == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.FailedAttempts, 0).SetProperty(t => t.LockedUntilUtc, (DateTime?)null), ct);

    /// <summary>A wrong PIN: when it was the last allowed attempt, locks the lookup for a day. True if it locked.</summary>
    public async Task<bool> LockIfExhaustedAsync(int orderId, DateTime nowUtc, CancellationToken ct) =>
        await db.TrackingAccesses
            .Where(t => t.ServiceOrderId == orderId && t.FailedAttempts >= TrackingAccess.MaxFailures)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.FailedAttempts, 0)
                .SetProperty(t => t.LockedUntilUtc, nowUtc + TrackingAccess.LockTime), ct) == 1;
}
