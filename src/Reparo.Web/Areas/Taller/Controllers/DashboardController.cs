using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller")]
public sealed class DashboardController(ReparoDbContext db) : TallerController
{
    public sealed record StatusCount(OrderStatus Code, string Name, bool IsOpen, int Count);

    /// <summary>
    /// Orders per status. RIGHT JOIN (.NET 10 <c>RightJoin</c>) against the OrderStatuses table, so every
    /// status shows up, also the ones with no orders, in the workflow's order.
    /// </summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var counts = await db.ServiceOrders
            .RightJoin(db.OrderStatuses, o => o.Status, s => s.Code, (o, s) => new { Status = s, OrderId = o == null ? (int?)null : o.Id })
            .GroupBy(x => new { x.Status.Code, x.Status.Name, x.Status.IsOpen, x.Status.SortOrder })
            .OrderBy(g => g.Key.SortOrder)
            .Select(g => new StatusCount(g.Key.Code, g.Key.Name, g.Key.IsOpen, g.Count(x => x.OrderId != null)))
            .ToListAsync(ct);
        return View(counts);
    }
}
