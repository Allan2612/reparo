using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reparo.Web.Data;

namespace Reparo.Web.Areas.Taller.Controllers;

/// <summary>Base for the staff area: only Admin and Tecnico accounts get in.</summary>
[Area("Taller")]
[Authorize(Roles = Roles.Staff)]
public abstract class TallerController : Controller
{
    protected string? CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
}
