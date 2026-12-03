using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Models;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller/ordenes")]
public sealed class OrdersController(ReparoDbContext db, OrderListQuery list, WarrantyChainQuery warrantyChain, TimeProvider clock) : TallerController
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    [HttpGet("")]
    public async Task<IActionResult> Index([FromQuery] OrderListFilter filter, CancellationToken ct) =>
        View(await list.RunAsync(filter, CurrentUserId, ct));

    [HttpGet("nueva")]
    public async Task<IActionResult> Create(string? telefono, string? garantia, CancellationToken ct)
    {
        var input = new NewOrderInput { WarrantyOfCode = garantia };
        if (!string.IsNullOrWhiteSpace(telefono))
        {
            var digits = new string(telefono.Where(char.IsAsciiDigit).ToArray());
            var known = await db.Customers.Where(c => c.Phone == digits).Select(c => new { c.Name, c.Email }).FirstOrDefaultAsync(ct);
            input.Phone = telefono;
            if (known is not null) (input.CustomerName, input.Email) = (known.Name, known.Email);
        }
        return View(input);
    }

    /// <summary>
    /// Reception: find or create the customer by phone, create the order and its lookup PIN, all or nothing
    /// in one explicit transaction. The PIN is shown once, to print on the receipt.
    /// </summary>
    [HttpPost("nueva")]
    public async Task<IActionResult> Create(NewOrderInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(input);

        ServiceOrder? warrantyOf = null;
        if (!string.IsNullOrWhiteSpace(input.WarrantyOfCode))
        {
            warrantyOf = OrderCode.TryParse(input.WarrantyOfCode, out var parentId)
                ? await db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == parentId, ct)
                : null;
            if (warrantyOf is null)
            {
                ModelState.AddModelError(nameof(input.WarrantyOfCode), "No existe una orden con ese código.");
                return View(input);
            }
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        ServiceOrder order;
        string pin;
        try
        {
            var phone = new string(input.Phone.Where(char.IsAsciiDigit).ToArray());
            var customer = await db.Customers.FirstOrDefaultAsync(c => c.Phone == phone, ct);
            if (customer is null)
            {
                customer = new Customer(input.CustomerName, input.Phone, input.Email);
                db.Customers.Add(customer);
            }
            else
            {
                // The phone already belongs to a customer: keep their name (a relative may bring the device with
                // the same phone, and renaming would rewrite every past order). Only fill in a missing email.
                if (customer.Email is null && !string.IsNullOrWhiteSpace(input.Email))
                    customer.Update(customer.Name, customer.Phone, input.Email);
                if (!string.Equals(customer.Name, input.CustomerName.Trim(), StringComparison.OrdinalIgnoreCase))
                    TempData["Info"] = $"Ese teléfono ya era de {customer.Name}; la orden quedó a su nombre. Si es otra persona, use otro teléfono.";
            }

            order = new ServiceOrder(customer, new DeviceInfo(input.DeviceType, input.Brand, input.Model, input.SerialNumber),
                input.ReportedFault, input.Accessories, input.DiagnosisFee, User.ToActor(), Now, warrantyOf);
            pin = order.IssueTrackingPin();
            db.ServiceOrders.Add(order);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DomainException e)
        {
            ModelState.AddModelError(string.Empty, e.Message);
            return View(input);
        }

        TempData["Pin"] = pin;
        TempData["Ok"] = $"Orden {order.Code} recibida.";
        return RedirectToAction(nameof(Details), new { id = order.Id });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var order = await db.ServiceOrders
            .Include(o => o.Customer).Include(o => o.QuoteLines).Include(o => o.Payments).Include(o => o.History)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();

        var names = await db.Users.ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var since = Now.AddDays(-90);

        // EXISTS: was a device with this serial number delivered recently? (possible warranty return)
        int? recentRepair = order.SerialNumber is null || order.ParentOrderId is not null ? null : await db.ServiceOrders
            .Where(p => p.Id != order.Id && p.SerialNumber == order.SerialNumber && p.Status == OrderStatus.Delivered && p.DeliveredAtUtc >= since)
            .Select(p => (int?)p.Id)
            .FirstOrDefaultAsync(ct);

        // Recursive CTE over ParentOrderId, only when this order is part of a warranty chain.
        var inChain = order.ParentOrderId is not null || await db.ServiceOrders.AnyAsync(c => c.ParentOrderId == order.Id, ct);
        var (chain, chainSql) = inChain ? await warrantyChain.WarrantyChainAsync(order.Id, ct) : ([], null);

        var decidedBy = order.QuoteDecidedById is null ? null : names.GetValueOrDefault(order.QuoteDecidedById);
        var lastNote = order.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id).LastOrDefault()?.Note;

        return View(new OrderDetails
        {
            NextStep = NextStep.For(order, decidedBy, lastNote, Now),
            NowUtc = Now,
            WarrantyChain = chain,
            WarrantyChainSql = chainSql,
            Order = order,
            History = [.. order.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id).Select(h => new HistoryRow(h.From, h.To, h.AtUtc, h.ByName, h.Note))],
            Payments = [.. order.Payments.OrderBy(p => p.AtUtc).Select(p => new PaymentRow(p.Kind, p.Method, p.Amount, p.AtUtc, names.GetValueOrDefault(p.ReceivedById, "?")))],
            Technicians = await ActiveTechniciansAsync(ct),
            AssignedName = order.AssignedToId is null ? null : names.GetValueOrDefault(order.AssignedToId),
            DecidedByName = decidedBy,
            RecentRepairOfSameSerial = recentRepair,
        });
    }

    [HttpPost("{id:int}/estado")]
    public Task<IActionResult> ChangeStatus(int id, byte[] rowVersion, OrderStatus to, string? note) =>
        to == OrderStatus.Abandoned && !User.IsInRole(Roles.Admin)
            ? Task.FromResult<IActionResult>(Forbid())
            : Change(id, rowVersion, o => o.ChangeStatus(to, User.ToActor(), Now, note), $"Estado cambiado a «{Labels.Of(to)}».");

    [HttpPost("{id:int}/asignar")]
    public async Task<IActionResult> Assign(int id, byte[] rowVersion, string? technicianId, CancellationToken ct)
    {
        if (technicianId is not null && !(await ActiveTechniciansAsync(ct)).Any(t => t.Id == technicianId))
            throw new DomainException("Ese técnico no existe o está desactivado.");
        return await Change(id, rowVersion, o => o.Assign(technicianId, Now), "Técnico asignado.");
    }

    [HttpPost("{id:int}/diagnostico")]
    public Task<IActionResult> Diagnose(int id, byte[] rowVersion, string? diagnosis) =>
        Change(id, rowVersion, o => o.SetDiagnosis(diagnosis, Now), "Diagnóstico guardado.");

    [HttpPost("{id:int}/cotizacion")]
    public Task<IActionResult> AddQuoteLine(int id, byte[] rowVersion, QuoteLineInput line)
    {
        if (!ModelState.IsValid) throw new DomainException(FirstError());
        return Change(id, rowVersion, o => o.AddQuoteLine(line.Kind, line.Description, line.Quantity, line.UnitPrice, Now), "Línea agregada.");
    }

    [HttpPost("{id:int}/cotizacion/{lineId:int}/quitar")]
    public Task<IActionResult> RemoveQuoteLine(int id, int lineId, byte[] rowVersion) =>
        Change(id, rowVersion, o => o.RemoveQuoteLine(lineId, Now), "Línea quitada.");

    /// <summary>The customer answered by phone; the staff member who took the call is recorded.</summary>
    [HttpPost("{id:int}/decision")]
    public Task<IActionResult> Decide(int id, byte[] rowVersion, bool approve) =>
        Change(id, rowVersion, o => o.DecideQuote(approve, DecisionChannel.Phone, CurrentUserId, Now),
            approve ? "Cotización aprobada por teléfono." : "Cotización rechazada por teléfono.");

    [HttpPost("{id:int}/pagos")]
    public Task<IActionResult> AddPayment(int id, byte[] rowVersion, PaymentInput payment)
    {
        if (!ModelState.IsValid) throw new DomainException(FirstError());
        return Change(id, rowVersion, o => o.AddPayment(payment.Kind, payment.Method, payment.Amount, User.ToActor(), Now),
            $"Pago de {payment.Amount.Colones()} registrado.");
    }

    /// <summary>
    /// Printable receipt: reception (what was left and the shop's terms) or delivery (quote, payments, warranty).
    /// The PIN only exists in plain text right after it is issued, so it reaches this page by POST from the
    /// order page, never in the URL.
    /// </summary>
    [HttpGet("{id:int}/comprobante")]
    [HttpPost("{id:int}/comprobante")]
    public async Task<IActionResult> Receipt(int id, string? pin, CancellationToken ct)
    {
        var order = await db.ServiceOrders
            .Include(o => o.Customer).Include(o => o.QuoteLines).Include(o => o.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        ViewData["Pin"] = Request.Method == HttpMethods.Post ? pin : null;
        return View(order);
    }

    /// <summary>New lookup PIN (the customer lost the receipt). The old one stops working.</summary>
    [HttpPost("{id:int}/pin")]
    public async Task<IActionResult> ReissuePin(int id, CancellationToken ct)
    {
        var order = await db.ServiceOrders.Include(o => o.Tracking).FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();
        TempData["Pin"] = order.IssueTrackingPin();
        await db.SaveChangesAsync(ct);
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Loads the order, checks it against the RowVersion the form was rendered with, applies one domain
    /// change and saves. A broken rule or a conflict becomes a message (see DomainErrorsFilter).
    /// </summary>
    private async Task<IActionResult> Change(int id, byte[] rowVersion, Action<ServiceOrder> change, string ok)
    {
        var order = await db.ServiceOrders
            .Include(o => o.QuoteLines).Include(o => o.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Id == id);
        if (order is null) return NotFound();

        db.Entry(order).Property(o => o.RowVersion).OriginalValue = rowVersion;
        change(order);
        await db.SaveChangesAsync();
        TempData["Ok"] = ok;
        return RedirectToAction(nameof(Details), new { id });
    }

    private Task<List<StaffOption>> ActiveTechniciansAsync(CancellationToken ct) =>
        (from u in db.Users
         join ur in db.UserRoles on u.Id equals ur.UserId
         join r in db.Roles on ur.RoleId equals r.Id
         where u.IsActive && r.Name == Roles.Technician
         orderby u.FullName
         select new StaffOption(u.Id, u.FullName)).ToListAsync(ct);

    private string FirstError() =>
        ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).FirstOrDefault(m => m.Length > 0) ?? "Revise los datos.";
}
