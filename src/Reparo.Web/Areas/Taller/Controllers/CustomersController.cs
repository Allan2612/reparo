using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Models;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Data;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller/clientes")]
public sealed class CustomersController(ReparoDbContext db, CustomerQueries customers) : TallerController
{
    public sealed record SearchPage(string? Q, IReadOnlyList<CustomerQueries.CustomerMatch> Matches, string? Sql, IReadOnlyList<RecentCustomer> Recent);

    public sealed record RecentCustomer(int Id, string Name, string Phone, int Orders, DateTime LastOrderUtc);

    public sealed record CustomerPage(int Id, string Name, string Phone, string? Email, IReadOnlyList<OrderRow> Orders,
        IReadOnlyList<CustomerQueries.TimelineRow> Timeline, string TimelineSql);

    /// <summary>Find a customer by name, phone or a device's serial number (UNION of the three searches).</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2) return View(new SearchPage(q, [], null, await RecentAsync(ct)));
        var (matches, sql) = await customers.FindCustomersAsync(q, ct);
        return View(new SearchPage(q, matches, sql, []));
    }

    /// <summary>Customers with the most recent orders: GROUP BY customer, then joined to Customers.</summary>
    private Task<List<RecentCustomer>> RecentAsync(CancellationToken ct) => db.ServiceOrders
        .GroupBy(o => o.CustomerId)
        .Select(g => new { CustomerId = g.Key, Orders = g.Count(), Last = g.Max(o => o.CreatedAtUtc) })
        .OrderByDescending(x => x.Last)
        .Take(12)
        .Join(db.Customers, x => x.CustomerId, c => c.Id, (x, c) => new RecentCustomer(c.Id, c.Name, c.Phone, x.Orders, x.Last))
        .ToListAsync(ct);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (customer is null) return NotFound();

        var orders = await db.ServiceOrders
            .Where(o => o.CustomerId == id)
            .LeftJoin(db.Users, o => o.AssignedToId, u => u.Id, (o, u) => new { o, Tech = u == null ? null : u.FullName })
            .OrderByDescending(x => x.o.CreatedAtUtc)
            .Select(x => new OrderRow(x.o.Id, customer.Name, id, x.o.DeviceType + " " + x.o.Brand + " " + x.o.Model,
                x.o.Status, x.Tech, x.o.CreatedAtUtc, x.o.StatusChangedAtUtc))
            .ToListAsync(ct);
        var (timeline, sql) = await customers.CustomerTimelineAsync(id, ct);

        return View(new CustomerPage(customer.Id, customer.Name, customer.Phone, customer.Email, orders, timeline, sql));
    }
}
