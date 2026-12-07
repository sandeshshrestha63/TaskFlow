using System.ComponentModel.DataAnnotations;
using System.Text;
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
    // Each logged-in user's own name and email. A new email only takes effect from the link sent to it.
    public class ProfileModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly EmployeeService _employees;
        private readonly IEmailSender _emailSender;
        private readonly IConfiguration _configuration;

        public ProfileModel(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager,
            EmployeeService employees, IEmailSender emailSender, IConfiguration configuration)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _employees = employees;
            _emailSender = emailSender;
            _configuration = configuration;
        }

        // Each form checks its own fields (the page has two forms), so no attributes; nullable so .NET adds no "required" errors.
        [BindProperty] public string? FirstName { get; set; }
        [BindProperty] public string? LastName { get; set; }
        [BindProperty] public string? NewEmail { get; set; }

        public string Email { get; private set; } = string.Empty;
        public bool EmailConfirmed { get; private set; }
        public bool CanSendEmail => SmtpEmailSender.IsConfigured(_configuration);

        public async Task<IActionResult> OnGetAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();
            Load(user);
            var parts = (user.FullName ?? "").Split(' ', 2);
            (FirstName, LastName) = (parts[0], parts.Length > 1 ? parts[1] : "");
            return Page();
        }

        public async Task<IActionResult> OnPostNameAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            (FirstName, LastName) = ((FirstName ?? "").Trim(), (LastName ?? "").Trim()); // blank fields bind as null
            if (FirstName.Length is 0 or > 50 || LastName.Length is 0 or > 50)
            {
                ModelState.AddModelError(nameof(FirstName), "Enter a first and last name (up to 50 characters each).");
                Load(user);
                return Page();
            }

            await _employees.UpdateOwnNameAsync(user, FirstName, LastName);
            await _signInManager.RefreshSignInAsync(user); // the name shown in the menu comes from the login
            TempData["success"] = "Your name has been updated.";
            return RedirectToPage();
        }

        // Called by the theme picker (site.js) so the choice follows the person to every device.
        public async Task<IActionResult> OnPostThemeAsync(string? theme)
        {
            if (theme is not ("light" or "dark" or "system"))
                return BadRequest();
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();
            user.Theme = theme;
            await _userManager.UpdateAsync(user);
            await _signInManager.RefreshSignInAsync(user); // the theme rides in the login, read by _ThemeScript
            return new NoContentResult();
        }

        public async Task<IActionResult> OnPostEmailAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            NewEmail = (NewEmail ?? "").Trim();
            string? error =
                !CanSendEmail ? "Email isn't set up on this site, so ask your admin to change it."
                : !new EmailAddressAttribute().IsValid(NewEmail) || NewEmail.Length > 256 ? "Enter a valid email address."
                : string.Equals(NewEmail, user.Email, StringComparison.OrdinalIgnoreCase) ? "That's already your email."
                : await _userManager.FindByEmailAsync(NewEmail) != null ? "Another account already uses this email."
                : null;
            if (error != null)
            {
                ModelState.AddModelError(nameof(NewEmail), error);
                Load(user);
                return Page();
            }

            var token = await _userManager.GenerateChangeEmailTokenAsync(user, NewEmail);
            if (await SendLinkAsync(user, NewEmail, token, changeTo: NewEmail,
                    "Confirm your new TaskFlow email",
                    "Someone asked to make this the email for their TaskFlow account. If it was you,"))
                TempData["success"] = $"We sent a link to {NewEmail}. Your email changes when you open it (within 2 hours).";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostConfirmAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();
            if (CanSendEmail && !user.EmailConfirmed)
            {
                if (await SendLinkAsync(user, user.Email!, await _userManager.GenerateEmailConfirmationTokenAsync(user), changeTo: null,
                        "Confirm your TaskFlow email", "Please confirm this is your email for TaskFlow:"))
                    TempData["success"] = $"We sent a confirmation link to {user.Email}.";
            }
            return RedirectToPage();
        }

        // False (with an error toast) when the mail server refuses; nothing has changed yet in that case.
        private async Task<bool> SendLinkAsync(ApplicationUser user, string to, string token, string? changeTo, string subject, string intro)
        {
            var code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var company = await _userManager.Users.Where(u => u.Id == user.Id).Select(u => u.Company).SingleAsync();
            var link = Company.EmailLink(company, Request, _configuration["App:BaseDomain"],
                Url.Page("/Account/ConfirmEmail", null, new { area = "Identity", userId = user.Id, code, email = changeTo })!);
            try
            {
                await _emailSender.SendEmailAsync(to, subject,
                    $"{intro} <a href=\"{System.Text.Encodings.Web.HtmlEncoder.Default.Encode(link)}\">confirm this email</a>.<br>The link works for 2 hours. If it wasn't you, ignore this email.");
                return true;
            }
            catch (Exception)
            {
                TempData["error"] = "The email couldn't be sent. Try again later, or ask your admin.";
                return false;
            }
        }

        private void Load(ApplicationUser user)
        {
            Email = user.Email ?? "";
            EmailConfirmed = user.EmailConfirmed;
        }
    }
}
