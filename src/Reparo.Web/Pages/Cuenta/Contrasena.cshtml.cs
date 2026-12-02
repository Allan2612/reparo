using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Reparo.Web.Data;

namespace Reparo.Web.Pages.Cuenta;

public class ContrasenaModel(UserManager<StaffUser> users, SignInManager<StaffUser> signIn) : PageModel
{
    [BindProperty]
    public ChangeInput Input { get; set; } = new();

    public bool Changed { get; private set; }

    public sealed class ChangeInput
    {
        [Required(ErrorMessage = "Escriba su contraseña actual.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña actual")]
        public string Current { get; set; } = "";

        [Required(ErrorMessage = "Escriba la contraseña nueva.")]
        [StringLength(128, MinimumLength = 12, ErrorMessage = "La contraseña nueva debe tener al menos 12 caracteres.")]
        [DataType(DataType.Password)]
        [Display(Name = "Contraseña nueva")]
        public string New { get; set; } = "";

        [Compare(nameof(New), ErrorMessage = "Las contraseñas no coinciden.")]
        [DataType(DataType.Password)]
        [Display(Name = "Repita la contraseña nueva")]
        public string Confirm { get; set; } = "";
    }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        var result = await users.ChangePasswordAsync(user, Input.Current, Input.New);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Errors.Any(e => e.Code == "PasswordMismatch")
                ? "La contraseña actual no es correcta."
                : "No se pudo cambiar la contraseña. Use al menos 12 caracteres.");
            return Page();
        }

        // The security stamp changed, so other sessions of this user end; keep this one.
        await signIn.RefreshSignInAsync(user);
        Changed = true;
        ModelState.Clear();
        Input = new();
        return Page();
    }
}
