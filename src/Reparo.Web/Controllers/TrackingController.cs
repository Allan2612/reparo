using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Controllers;

/// <summary>
/// The customer's lookup: order code + the PIN printed on the receipt. Nothing goes in the URL (it would end
/// up in logs and browser history): every step is a POST that sends code and PIN again and checks them again.
/// Limits: per client IP (rate limiter "lookup") and per order (5 wrong PINs lock that order's lookup for a day).
/// </summary>
[AllowAnonymous]
[EnableRateLimiting("lookup")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)] // pages carry the PIN in hidden fields
public sealed class TrackingController(ReparoDbContext db, TrackingGate gate, TimeProvider clock) : Controller
{
    private const string NotFoundMessage = "No encontramos una orden con ese código y PIN. Revise el comprobante.";
    private const string LockedMessage = "La consulta de esta orden está bloqueada por varios intentos fallidos. Intente mañana o llame al taller.";

    public sealed class LookupInput
    {
        [Required(ErrorMessage = "Escriba el código de la orden.")]
        [StringLength(12)]
        [Display(Name = "Código de la orden")]
        public string Codigo { get; set; } = "";

        [Required(ErrorMessage = "Escriba el PIN del comprobante.")]
        [StringLength(12)]
        [Display(Name = "PIN")]
        public string Pin { get; set; } = "";
    }

    public sealed record TrackingStep(OrderStatus Status, DateTime AtUtc);

    public sealed class TrackingView
    {
        public required LookupInput Lookup { get; init; }
        public required ServiceOrder Order { get; init; }
        public required string FirstName { get; init; }
        public required IReadOnlyList<TrackingStep> Steps { get; init; }
        public string? Message { get; init; }
        public string? Error { get; init; }

        public bool CanDecide => Order.Status == OrderStatus.AwaitingApproval && Order.QuoteDecision == QuoteDecision.Pending;
        public bool ShowQuote => Order.QuoteLines.Count > 0 && Order.Status != OrderStatus.Diagnosing;
        public string RowVersion => Convert.ToBase64String(Order.RowVersion);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>The lookup result is only ever a POST response; reloading it or going back lands on the form.</summary>
    [HttpGet("consulta")]
    public IActionResult FindAgain() => Redirect("/");

    [HttpPost("consulta")]
    public async Task<IActionResult> Find(LookupInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("~/Views/Home/Index.cshtml", input);
        var (order, error) = await VerifyAsync(input, ct);
        return order is null ? LookupFailed(input, error!) : View("Details", Build(input, order));
    }

    [HttpPost("consulta/decision")]
    public async Task<IActionResult> Decide(LookupInput input, bool approve, byte[] rowVersion, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View("~/Views/Home/Index.cshtml", input);
        var (order, error) = await VerifyAsync(input, ct);
        if (order is null) return LookupFailed(input, error!);

        try
        {
            db.Entry(order).Property(o => o.RowVersion).OriginalValue = rowVersion;
            order.DecideQuote(approve, DecisionChannel.Web, null, Now);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception e) when (e is DomainException or DbUpdateConcurrencyException)
        {
            await db.Entry(order).ReloadAsync(ct);
            return View("Details", Build(input, order, error: e is DomainException d
                ? d.Message
                : "La orden cambió mientras usted la veía. Revise la información actualizada."));
        }

        return View("Details", Build(input, order, message: approve
            ? "Gracias: la reparación quedó aprobada. Le avisaremos cuando el equipo esté listo."
            : "Listo: la cotización quedó rechazada. Puede retirar su equipo; se cobra solo el diagnóstico."));
    }

    /// <summary>
    /// One query for "code does not exist" and "wrong PIN", with the same message and similar timing, so the
    /// page does not tell which one it was. Each attempt first takes a slot in the database (TrackingGate),
    /// so parallel guesses still stop at the limit.
    /// </summary>
    private async Task<(ServiceOrder? Order, string? Error)> VerifyAsync(LookupInput input, CancellationToken ct)
    {
        var order = OrderCode.TryParse(input.Codigo, out var id)
            ? await db.ServiceOrders
                .Include(o => o.Tracking).Include(o => o.Customer).Include(o => o.QuoteLines).Include(o => o.Payments).Include(o => o.History)
                .AsSplitQuery()
                .FirstOrDefaultAsync(o => o.Id == id, ct)
            : null;

        if (order?.Tracking is null || !order.IsTrackable(Now))
        {
            TrackingAccess.SpendVerificationTime(input.Pin);
            return (null, NotFoundMessage);
        }
        if (!await gate.TryTakeAttemptAsync(order.Id, Now, ct)) return (null, LockedMessage);

        if (order.Tracking.Matches(input.Pin))
        {
            await gate.ResetAsync(order.Id, ct);
            return (order, null);
        }
        return (null, await gate.LockIfExhaustedAsync(order.Id, Now, ct) ? LockedMessage : NotFoundMessage);
    }

    private ViewResult LookupFailed(LookupInput input, string error)
    {
        ModelState.AddModelError(string.Empty, error);
        input.Pin = "";
        return View("~/Views/Home/Index.cshtml", input);
    }

    // Only what the customer needs: first name, device, status, dates, quote. No phone, serial or staff names.
    private static TrackingView Build(LookupInput input, ServiceOrder order, string? message = null, string? error = null) => new()
    {
        Lookup = input,
        Order = order,
        FirstName = PersonName.First(order.Customer.Name),
        Steps = [.. order.History.OrderBy(h => h.AtUtc).ThenBy(h => h.Id).Select(h => new TrackingStep(h.To, h.AtUtc))],
        Message = message,
        Error = error,
    };
}
