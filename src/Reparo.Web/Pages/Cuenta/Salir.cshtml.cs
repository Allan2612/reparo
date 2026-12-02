using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Reparo.Web.Data;

namespace Reparo.Web.Pages.Cuenta;

/// <summary>Sign-out is a POST only (a link or an image on another site cannot sign someone out).</summary>
public class SalirModel(SignInManager<StaffUser> signIn) : PageModel
{
    public IActionResult OnGet() => RedirectToPage("/Cuenta/Entrar");

    public async Task<IActionResult> OnPostAsync()
    {
        await signIn.SignOutAsync();
        return LocalRedirect("/");
    }
}
