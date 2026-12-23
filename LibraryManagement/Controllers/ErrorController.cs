using Microsoft.AspNetCore.Mvc;

namespace LibraryManagement.Controllers;

/// <summary>/403, /404, /error (Program.cs: UseStatusCodePagesWithReExecute("/error", "?code={0}") + UseExceptionHandler("/error")).</summary>
[IgnoreAntiforgeryToken]
public class ErrorController : Controller
{
    [HttpGet("/403")]
    public IActionResult AccessDenied() => View("AccessDenied");

    [HttpGet("/404")]
    public IActionResult NotFoundPage()
    {
        Response.StatusCode = 404;
        return View("NotFound");
    }

    [Route("/error")]
    [AcceptVerbs("GET", "POST", "PUT", "DELETE", "PATCH")]
    public IActionResult Error(int? code)
    {
        var status = code ?? Response.StatusCode;
        if (status == 404)
        {
            Response.StatusCode = 404;
            return View("NotFound");
        }
        if (status == 403)
        {
            Response.StatusCode = 403;
            return View("AccessDenied");
        }
        if (status < 400) status = 500;
        Response.StatusCode = status;
        ViewData["Status"] = status;
        return View("Error");
    }
}
