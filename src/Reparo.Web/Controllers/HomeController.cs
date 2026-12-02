using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Reparo.Web.Models;

namespace Reparo.Web.Controllers;

[AllowAnonymous]
public class HomeController : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View(new TrackingController.LookupInput());

    // Any method: the status code pages re-execute the original request (a rejected POST stays a POST).
    [Route("error")]
    [Route("error/{code:int}")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code)
    {
        Response.StatusCode = code ?? StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel { StatusCode = Response.StatusCode, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
