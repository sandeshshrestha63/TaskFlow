using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TaskFlow.Models;

namespace TaskFlow.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        public IActionResult Index()
        {
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [AllowAnonymous]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            var model = new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier };

            // AppDbContext refuses cross-company and read-only writes with UnauthorizedAccessException: show why, as 403.
            if (HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>()?.Error is UnauthorizedAccessException blocked)
            {
                model.Message = blocked.Message;
                Response.StatusCode = StatusCodes.Status403Forbidden;
            }
            return View(model);
        }
        public IActionResult Debug()
        {
            return Content(string.Join("\n",
                User.Claims.Select(c => $"{c.Type}: {c.Value}")));
        }
    }
}
