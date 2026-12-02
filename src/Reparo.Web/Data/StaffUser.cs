using Microsoft.AspNetCore.Identity;

namespace Reparo.Web.Data;

/// <summary>A shop employee. Never deleted (orders and history point to it): deactivated instead.</summary>
public class StaffUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public static class Roles
{
    public const string Admin = "Admin";
    public const string Technician = "Tecnico";
    public const string Staff = Admin + "," + Technician;
}
