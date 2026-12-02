using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Areas.Taller.Queries;
using Reparo.Web.Data;
using Reparo.Web.Domain;
using Reparo.Web.Infrastructure;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller/reportes")]
public sealed class ReportsController(ReparoDbContext db, ReportQueries reports, TimeProvider clock) : TallerController
{
    public const int RetentionYears = 5;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    [HttpGet("")]
    public IActionResult Index() => View();

    [HttpGet("{slug:regex(^[[a-z-]]+$)}")]
    public async Task<IActionResult> Show(string slug, CancellationToken ct)
    {
        if (!ReportQueries.All.Any(r => r.Slug == slug)) return NotFound();
        return View(await reports.RunAsync(slug, ct));
    }

    public sealed record MaintenanceModel(int AbandonCandidates, int OldPins, int RetentionYears);

    [HttpGet("mantenimiento")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Maintenance(CancellationToken ct) =>
        View(new MaintenanceModel(await AbandonCandidates().CountAsync(ct), await OldPins().CountAsync(ct), RetentionYears));

    /// <summary>
    /// Orders ready for more than 90 days, found with NOT EXISTS, then marked one by one through the domain
    /// (never a bulk status UPDATE: each one needs its history line).
    /// </summary>
    [HttpPost("mantenimiento/abandonos")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> MarkAbandoned(CancellationToken ct)
    {
        var orders = await AbandonCandidates().Include(o => o.History).Include(o => o.QuoteLines).Include(o => o.Payments)
            .AsSplitQuery().ToListAsync(ct);
        foreach (var order in orders)
            order.ChangeStatus(OrderStatus.Abandoned, User.ToActor(), Now, "Sin retirar después de 90 días");
        await db.SaveChangesAsync(ct);
        TempData["Ok"] = $"{orders.Count} órdenes marcadas como abandonadas.";
        return RedirectToAction(nameof(Maintenance));
    }

    /// <summary>ExecuteDelete: PIN hashes of orders whose public lookup already closed are no longer needed.</summary>
    [HttpPost("mantenimiento/pines")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DeleteOldPins(CancellationToken ct)
    {
        var deleted = await OldPins().ExecuteDeleteAsync(ct);
        TempData["Ok"] = $"{deleted} PIN de órdenes cerradas borrados.";
        return RedirectToAction(nameof(Maintenance));
    }

    /// <summary>Stored procedure (created in a migration) with an OUTPUT parameter.</summary>
    [HttpPost("mantenimiento/anonimizar")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Anonymize(CancellationToken ct)
    {
        var count = new SqlParameter("@Count", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlAsync($"EXEC dbo.AnonymizeInactiveCustomers @Years = {RetentionYears}, @Now = {Now}, @Count = {count} OUTPUT", ct);
        TempData["Ok"] = $"{count.Value} clientes sin actividad en {RetentionYears} años quedaron anonimizados.";
        return RedirectToAction(nameof(Maintenance));
    }

    private IQueryable<ServiceOrder> AbandonCandidates()
    {
        var cutoff = Now - ServiceOrder.AbandonAfter;
        return db.ServiceOrders.Where(o => o.Status == OrderStatus.Ready
            && !db.StatusChanges.Any(h => h.ServiceOrderId == o.Id && h.AtUtc > cutoff));
    }

    private IQueryable<TrackingAccess> OldPins()
    {
        var cutoff = Now - ServiceOrder.TrackingClosesAfter;
        return db.TrackingAccesses.Where(t => db.ServiceOrders.Any(o => o.Id == t.ServiceOrderId
            && (o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Cancelled || o.Status == OrderStatus.Abandoned)
            && o.UpdatedAtUtc < cutoff));
    }
}
