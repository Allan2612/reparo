using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Models;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.Areas.Taller.Queries;

/// <summary>
/// The orders list. SQL it produces:
/// <list type="bullet">
/// <item>INNER JOIN Customers (every order has a customer);</item>
/// <item>LEFT JOIN AspNetUsers for the technician (.NET 10 <c>LeftJoin</c>; unassigned orders stay);</item>
/// <item>a correlated subquery for when the order entered its current status;</item>
/// <item>OFFSET/FETCH paging with a stable order (newest first, then id).</item>
/// </list>
/// </summary>
public sealed class OrderListQuery(ReparoDbContext db)
{
    public const int PageSize = 25;

    private static readonly OrderStatus[] Closed = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Abandoned];

    public async Task<OrderListPage> RunAsync(OrderListFilter filter, string? currentUserId, CancellationToken ct)
    {
        var rows = db.ServiceOrders
            .Join(db.Customers, o => o.CustomerId, c => c.Id, (o, c) => new { Order = o, Customer = c })
            .LeftJoin(db.Users, x => x.Order.AssignedToId, u => u.Id,
                (x, u) => new { x.Order, x.Customer, Technician = u == null ? null : u.FullName });

        if (filter.Estado.Count > 0)
            rows = rows.Where(x => filter.Estado.Contains(x.Order.Status));
        if (filter.Abiertas)
            rows = rows.Where(x => !Closed.Contains(x.Order.Status));
        if (filter.Mias && currentUserId is not null)
            rows = rows.Where(x => x.Order.AssignedToId == currentUserId);

        var q = filter.Q?.Trim();
        if (!string.IsNullOrEmpty(q))
        {
            // "R-00142" is a code; only digits (and spaces or dashes) is a phone or an order number; else text.
            var digits = new string(q.Where(char.IsAsciiDigit).ToArray());
            var onlyDigits = q.All(c => char.IsAsciiDigit(c) || c is ' ' or '-');
            if (char.ToUpperInvariant(q[0]) == 'R' && OrderCode.TryParse(q, out var id))
                rows = rows.Where(x => x.Order.Id == id);
            else if (onlyDigits && digits.Length >= 4)
            {
                var number = int.TryParse(digits, out var n) ? n : 0;
                rows = rows.Where(x => x.Customer.Phone.Contains(digits) || x.Order.Id == number);
            }
            else
            {
                var serial = q.ToUpperInvariant();
                rows = rows.Where(x => x.Customer.Name.Contains(q) || x.Order.SerialNumber!.Contains(serial) || x.Order.Model.Contains(q));
            }
        }

        var total = await rows.CountAsync(ct);
        var page = Math.Clamp(filter.Pagina, 1, Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)));
        filter.Pagina = page;

        var list = await rows
            .OrderByDescending(x => x.Order.CreatedAtUtc).ThenByDescending(x => x.Order.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(x => new OrderRow(
                x.Order.Id,
                x.Customer.Name,
                x.Customer.Id,
                x.Order.DeviceType + " " + x.Order.Brand + " " + x.Order.Model,
                x.Order.Status,
                x.Technician,
                x.Order.CreatedAtUtc,
                db.StatusChanges.Where(h => h.ServiceOrderId == x.Order.Id && h.To == x.Order.Status).Max(h => (DateTime?)h.AtUtc)))
            .ToListAsync(ct);

        // Totals per status for the filter chips (GROUP BY over every order, not just this page).
        var counts = await db.ServiceOrders.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        return new OrderListPage(filter, list, total, PageSize, counts);
    }
}
