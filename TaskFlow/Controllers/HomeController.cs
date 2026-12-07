using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Models;
using TaskFlow.ViewModels.Settings;

namespace TaskFlow.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        // Open to everyone: the login page on a company address shows it. The ?v= changes with each upload, so cache it long.
        [AllowAnonymous]
        [ResponseCache(Duration = 2592000, Location = ResponseCacheLocation.Any)]
        public async Task<IActionResult> CompanyLogo(int id, [FromServices] AppDbContext db, [FromServices] IWebHostEnvironment env, [FromServices] IOptions<AttachmentSettings> settings)
        {
            var file = await db.Companies.Where(c => c.Id == id).Select(c => c.LogoFile).FirstOrDefaultAsync();
            var path = file == null ? null : Path.Combine(Company.LogoFolder(Path.Combine(env.ContentRootPath, settings.Value.StorageRoot), id), Path.GetFileName(file));
            return path != null && System.IO.File.Exists(path)
                ? PhysicalFile(path, FileHelper.ImageContentType(Path.GetExtension(path)))
                : NotFound();
        }

        public IActionResult Index()
        {
            return View();
        }

        [AllowAnonymous] // linked from the sign-in pages and from Google's sign-in screen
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
                Response.Headers["X-Message"] = Uri.EscapeDataString(blocked.Message); // background saves (site.js data-ajax) show it as a toast
                Response.StatusCode = StatusCodes.Status403Forbidden;
            }
            return View(model);
        }
    }
}
