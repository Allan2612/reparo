using Microsoft.AspNetCore.Identity;

namespace Reparo.Web.Data;

/// <summary>
/// Creates the roles and, if no administrator exists yet, the first one from configuration
/// (Bootstrap:AdminUserName, Bootstrap:AdminFullName, Bootstrap:AdminPassword). It never changes an existing
/// account, so the variables can stay set without resetting anyone's password. Remove them after first run.
/// </summary>
public static class AdminBootstrap
{
    public static async Task RunAsync(IServiceProvider services, IConfiguration config)
    {
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<StaffUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in new[] { Roles.Admin, Roles.Technician })
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var userName = config["Bootstrap:AdminUserName"];
        var password = config["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password)) return;
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;

        var admin = new StaffUser { UserName = userName, FullName = config["Bootstrap:AdminFullName"] ?? userName };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded) throw new InvalidOperationException("No se pudo crear el administrador: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(admin, Roles.Admin);
    }
}
