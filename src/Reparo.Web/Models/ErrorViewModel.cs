namespace Reparo.Web.Models;

public class ErrorViewModel
{
    public int StatusCode { get; set; }
    public string? RequestId { get; set; }

    public (string Title, string Text) Message => StatusCode switch
    {
        404 => ("No encontramos esa página", "Revise la dirección o vuelva al inicio."),
        403 => ("Acceso denegado", "Su cuenta no tiene permiso para ver esta página."),
        429 => ("Demasiados intentos", "Espere unos minutos e intente de nuevo."),
        _ => ("Algo salió mal", "No pudimos completar la solicitud. Intente de nuevo en un momento."),
    };
}
