using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public class ForgotPasswordModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IEmailSender _emailSender;
        private readonly IConfiguration _configuration;

        public ForgotPasswordModel(UserManager<ApplicationUser> userManager, IEmailSender emailSender, IConfiguration configuration)
        {
            _userManager = userManager;
            _emailSender = emailSender;
            _configuration = configuration;
        }

        [BindProperty, Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        public bool Sent { get; private set; }

        public IActionResult OnGet() => SmtpEmailSender.IsConfigured(_configuration) ? Page() : NotFound();

        public async Task<IActionResult> OnPostAsync()
        {
            if (!SmtpEmailSender.IsConfigured(_configuration))
                return NotFound();
            if (!ModelState.IsValid)
                return Page();

            // Same answer whether or not the account exists, so the form can't be used to find accounts.
            Sent = true;

            var user = await _userManager.FindByEmailAsync(Email);
            bool active = user != null && await _userManager.Users.Where(u => u.Id == user.Id)
                .Select(u => u.IsActive && (u.Company == null || u.Company.IsActive)).SingleAsync();
            if (!active)
                return Page();

            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await _userManager.GeneratePasswordResetTokenAsync(user!)));
            var company = await _userManager.Users.Where(u => u.Id == user!.Id).Select(u => u.Company).SingleAsync();
            var link = TaskFlow.Models.Company.EmailLink(company, Request, _configuration["App:BaseDomain"],
                Url.Page("/Account/ResetPassword", null, new { area = "Identity", code, email = Email })!);
            await _emailSender.SendEmailAsync(Email, "Reset your TaskFlow password",
                $"Someone asked to reset the password for this TaskFlow account. <a href=\"{HtmlEncoder.Default.Encode(link)}\">Choose a new password</a>.<br>If it wasn't you, ignore this email.");

            return Page();
        }
    }
}
