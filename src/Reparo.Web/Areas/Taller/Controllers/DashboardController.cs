using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller")]
public sealed class DashboardController(ReparoDbContext db, ReportQueries reports, TimeProvider clock) : TallerController
{
    public sealed record StatusCount(OrderStatus Code, string Name, bool IsOpen, int Count);

    public sealed record DashboardModel(
        IReadOnlyList<StatusCount> Statuses,
        int ReadyToCollect, decimal ToCollect,
        int AwaitingAnswer, int Stalled, int Mine,
        IReadOnlyList<ReportQueries.CashRow> Cash,
        IReadOnlyList<ReportQueries.LatestActivityRow> Activity);

    private static readonly OrderStatus[] Closed = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Abandoned];

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var stalledCutoff = now.AddDays(-7);
        var me = CurrentUserId;

        // Ready devices that still owe money: the v_OrderBalances view joined to the orders.
        var toCollect = await db.OrderBalances
            .Join(db.ServiceOrders, b => b.ServiceOrderId, o => o.Id, (b, o) => new { b.Balance, o.Status })
            .Where(x => x.Status == OrderStatus.Ready && x.Balance > 0)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Sum = g.Sum(x => x.Balance) })
            .FirstOrDefaultAsync(ct);

        var model = new DashboardModel(
            await StatusCountsAsync(ct),
            toCollect?.Count ?? 0, toCollect?.Sum ?? 0m,
            await db.ServiceOrders.CountAsync(o => o.Status == OrderStatus.AwaitingApproval && o.QuoteDecision == QuoteDecision.Pending, ct),
            await db.ServiceOrders.CountAsync(o => !Closed.Contains(o.Status) && !db.StatusChanges.Any(h => h.ServiceOrderId == o.Id && h.AtUtc >= stalledCutoff), ct),
            me is null ? 0 : await db.ServiceOrders.CountAsync(o => o.AssignedToId == me && !Closed.Contains(o.Status), ct),
            (await reports.CashRowsAsync(14, ct)).Rows,
            (await reports.LatestActivityRowsAsync(8, ct)).Rows);
        return View(model);
    }

    /// <summary>RIGHT JOIN (.NET 10 <c>RightJoin</c>) against OrderStatuses: every status, also the empty ones.</summary>
    internal Task<List<StatusCount>> StatusCountsAsync(CancellationToken ct) => db.ServiceOrders
        .RightJoin(db.OrderStatuses, o => o.Status, s => s.Code, (o, s) => new { Status = s, OrderId = o == null ? (int?)null : o.Id })
        .GroupBy(x => new { x.Status.Code, x.Status.Name, x.Status.IsOpen, x.Status.SortOrder })
        .OrderBy(g => g.Key.SortOrder)
        .Select(g => new StatusCount(g.Key.Code, g.Key.Name, g.Key.IsOpen, g.Count(x => x.OrderId != null)))
        .ToListAsync(ct);
}
