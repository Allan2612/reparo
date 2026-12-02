using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Reparo.Web.Data;

namespace Reparo.Web.Pages.Cuenta;

[AllowAnonymous]
public class EntrarModel(SignInManager<StaffUser> signIn, UserManager<StaffUser> users) : PageModel
{
    [BindProperty]
    public LoginInput Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? Error { get; private set; }

    public sealed class LoginInput
    {
        [Required(ErrorMessage = "Escriba su usuario.")]
        [Display(Name = "Usuario")]
        [StringLength(256)]
        public string UserName { get; set; } = "";

        [Required(ErrorMessage = "Escriba su contraseña.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña")]
        [StringLength(256)]
        public string Password { get; set; } = "";
    }

    public IActionResult OnGet() => User.Identity?.IsAuthenticated == true ? LocalRedirect(SafeReturnUrl) : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        // Same message for every failure, so the page does not reveal which user names exist.
        var user = await users.FindByNameAsync(Input.UserName.Trim());
        if (user is not { IsActive: true })
        {
            Error = "Usuario o contraseña incorrectos.";
            return Page();
        }

        var result = await signIn.PasswordSignInAsync(user, Input.Password, isPersistent: false, lockoutOnFailure: true);
        if (result.Succeeded) return LocalRedirect(SafeReturnUrl);

        Error = result.IsLockedOut
            ? "La cuenta quedó bloqueada por varios intentos fallidos. Intente de nuevo en 15 minutos."
            : "Usuario o contraseña incorrectos.";
        return Page();
    }

    private string SafeReturnUrl => Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "/taller";
}
