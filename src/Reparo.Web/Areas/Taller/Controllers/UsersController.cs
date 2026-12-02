using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.Areas.Taller.Controllers;

[Route("taller/usuarios")]
[Authorize(Roles = Roles.Admin)]
public sealed class UsersController(ReparoDbContext db, UserManager<StaffUser> users, TimeProvider clock) : TallerController
{
    public sealed record UserRow(string Id, string UserName, string FullName, string Role, bool IsActive, int OpenOrders);

    public sealed class NewUserInput
    {
        [Required(ErrorMessage = "Escriba el usuario.")]
        [RegularExpression("^[a-z0-9._-]{3,40}$", ErrorMessage = "Use de 3 a 40 letras minúsculas, números, punto, guion o guion bajo.")]
        [Display(Name = "Usuario")]
        public string UserName { get; set; } = "";

        [Required(ErrorMessage = "Escriba el nombre completo.")]
        [StringLength(120)]
        [Display(Name = "Nombre completo")]
        public string FullName { get; set; } = "";

        [Display(Name = "Rol")]
        public string Role { get; set; } = Roles.Technician;

        [Required(ErrorMessage = "Escriba una contraseña temporal.")]
        [StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña debe tener al menos 12 caracteres.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña temporal")]
        public string Password { get; set; } = "";
    }

    public sealed record UsersPage(IReadOnlyList<UserRow> Users, NewUserInput NewUser);

    private static readonly OrderStatus[] Closed = [OrderStatus.Delivered, OrderStatus.Cancelled, OrderStatus.Abandoned];

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(new UsersPage(await LoadAsync(ct), new NewUserInput()));

    [HttpPost("")]
    public async Task<IActionResult> Create([Bind(Prefix = "NewUser")] NewUserInput input, CancellationToken ct)
    {
        if (input.Role is not (Roles.Admin or Roles.Technician)) ModelState.AddModelError("NewUser.Role", "Rol no válido.");
        if (!ModelState.IsValid) return View(nameof(Index), new UsersPage(await LoadAsync(ct), input));

        var user = new StaffUser { UserName = input.UserName, FullName = input.FullName.Trim() };
        var result = await users.CreateAsync(user, input.Password);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Errors.Any(e => e.Code == "DuplicateUserName")
                ? "Ese usuario ya existe."
                : string.Join(" ", result.Errors.Select(e => e.Description)));
            return View(nameof(Index), new UsersPage(await LoadAsync(ct), input));
        }
        await users.AddToRoleAsync(user, input.Role);
        TempData["Ok"] = $"Usuario {user.UserName} creado. Pídale que cambie la contraseña al entrar.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Deactivate instead of delete: orders and history point to the user. The security stamp change ends
    /// their session within a minute; their open orders go back to unassigned in one bulk UPDATE.
    /// </summary>
    [HttpPost("{id}/desactivar")]
    public async Task<IActionResult> Deactivate(string id, CancellationToken ct)
    {
        if (id == CurrentUserId)
        {
            TempData[Infrastructure.DomainErrorsFilter.ErrorKey] = "No puede desactivar su propia cuenta.";
            return RedirectToAction(nameof(Index));
        }
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();

        user.IsActive = false;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await users.UpdateSecurityStampAsync(user);

        // Bulk update (ExecuteUpdate): only the assignment, never the status, so no history is skipped.
        var now = clock.GetUtcNow().UtcDateTime;
        var released = await db.ServiceOrders
            .Where(o => o.AssignedToId == id && !Closed.Contains(o.Status))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.AssignedToId, (string?)null).SetProperty(o => o.UpdatedAtUtc, now), ct);

        TempData["Ok"] = $"{user.FullName} quedó desactivado; {released} órdenes abiertas quedaron sin técnico.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id}/activar")]
    public async Task<IActionResult> Activate(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null) return NotFound();

        user.IsActive = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        TempData["Ok"] = $"{user.FullName} quedó activo.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Users with their role and how many open orders each has (correlated COUNT subquery).</summary>
    private Task<List<UserRow>> LoadAsync(CancellationToken ct) =>
        (from u in db.Users
         join ur in db.UserRoles on u.Id equals ur.UserId
         join r in db.Roles on ur.RoleId equals r.Id
         orderby u.IsActive descending, u.FullName
         select new UserRow(u.Id, u.UserName!, u.FullName, r.Name!, u.IsActive,
             db.ServiceOrders.Count(o => o.AssignedToId == u.Id && !Closed.Contains(o.Status))))
        .ToListAsync(ct);
}
