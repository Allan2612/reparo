using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Reparo.Web.Domain;

namespace Reparo.Web.Infrastructure;

/// <summary>
/// Turns a broken business rule or an edit conflict into a message on the page instead of an error 500.
/// Actions that change an order follow Post/Redirect/Get, so the message goes to TempData and the user is
/// sent back to the order (or to the page they came from).
/// </summary>
public sealed class DomainErrorsFilter(ITempDataDictionaryFactory tempData) : IExceptionFilter
{
    public const string ErrorKey = "Error";

    public void OnException(ExceptionContext context)
    {
        var message = context.Exception switch
        {
            DomainException e => e.Message,
            DbUpdateConcurrencyException => "Otra persona cambió esta orden mientras usted la tenía abierta. Revise los datos actuales e intente de nuevo.",
            _ => null,
        };
        if (message is null) return;

        tempData.GetTempData(context.HttpContext)[ErrorKey] = message;
        context.Result = context.RouteData.Values.TryGetValue("id", out var id) && id is not null
            ? new RedirectToActionResult("Details", null, new { id })
            : new LocalRedirectResult(LocalReferer(context.HttpContext) ?? "/taller");
        context.ExceptionHandled = true;
    }

    private static string? LocalReferer(HttpContext http) =>
        Uri.TryCreate(http.Request.Headers.Referer, UriKind.Absolute, out var uri) && uri.Host == http.Request.Host.Host
            ? uri.PathAndQuery
            : null;
}
