using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // Opened from an emailed link: confirms the current email, or (with email=) switches the account to a new one.
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public class ConfirmEmailModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly EmployeeService _employees;

        public ConfirmEmailModel(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager, EmployeeService employees)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _employees = employees;
        }

        public string Message { get; private set; } = string.Empty;
        public bool Succeeded { get; private set; }

        public async Task<IActionResult> OnGetAsync(string? userId, string? code, string? email)
        {
            var user = userId == null || code == null ? null : await _userManager.FindByIdAsync(userId);
            if (user == null)
                return Show(false, "This link is invalid or has expired.");

            // Logged in as someone else, the change would be checked against that person's company; keep it simple.
            var signedInId = _userManager.GetUserId(User);
            if (signedInId != null && signedInId != user.Id)
                return Show(false, "You're logged in as someone else. Log out, then open the link again.");

            string token;
            try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code!)); }
            catch (FormatException) { return Show(false, "This link is invalid or has expired."); }

            if (email != null)
            {
                var error = await _employees.ConfirmEmailChangeAsync(user, email, token);
                if (error != null)
                    return Show(false, error);
                if (signedInId != null)
                    await _signInManager.RefreshSignInAsync(user); // the change ends other sessions, not this one
                return Show(true, $"Your email is now {email}. Use it to log in from now on.");
            }

            var result = await _userManager.ConfirmEmailAsync(user, token);
            return Show(result.Succeeded, result.Succeeded ? "Thanks, your email is confirmed." : "This link is invalid or has expired.");
        }

        private IActionResult Show(bool succeeded, string message)
        {
            (Succeeded, Message) = (succeeded, message);
            return Page();
        }
    }
}
