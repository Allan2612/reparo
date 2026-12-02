using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Models;
using Reparo.Web.Data;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller/clientes")]
public sealed class CustomersController(ReparoDbContext db) : TallerController
{
    public sealed record CustomerPage(int Id, string Name, string Phone, string? Email, IReadOnlyList<OrderRow> Orders);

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
                x.o.Status, x.Tech, x.o.CreatedAtUtc, null))
            .ToListAsync(ct);

        return View(new CustomerPage(customer.Id, customer.Name, customer.Phone, customer.Email, orders));
    }
}
