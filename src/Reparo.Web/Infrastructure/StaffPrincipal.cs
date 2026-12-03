using System.Security.Claims;
using Reparo.Web.Domain;

namespace Reparo.Web.Infrastructure;

/// <summary>The signed-in employee, as the domain and the views need it.</summary>
public static class StaffPrincipal
{
    public static Actor ToActor(this ClaimsPrincipal user) => new(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Sin sesión."),
        user.FullName());

    public static string FullName(this ClaimsPrincipal user) =>
        user.FindFirstValue(StaffClaimsFactory.FullNameClaim) ?? user.Identity?.Name ?? "";
}
