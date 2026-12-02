using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Reparo.Web.Data;
using Reparo.Web.Domain;

namespace Reparo.Web.Infrastructure;

/// <summary>Adds the employee's full name to the sign-in cookie, for the menu and the order history.</summary>
public sealed class StaffClaimsFactory(UserManager<StaffUser> users, RoleManager<IdentityRole> roles, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<StaffUser, IdentityRole>(users, roles, options)
{
    public const string FullNameClaim = "full_name";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(StaffUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(FullNameClaim, user.FullName));
        return identity;
    }
}

public static class StaffPrincipal
{
    public static Actor ToActor(this ClaimsPrincipal user) => new(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("Sin sesión."),
        user.FullName());

    public static string FullName(this ClaimsPrincipal user) =>
        user.FindFirstValue(StaffClaimsFactory.FullNameClaim) ?? user.Identity?.Name ?? "";
}
