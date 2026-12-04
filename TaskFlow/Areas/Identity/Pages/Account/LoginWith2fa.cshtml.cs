using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TaskFlow.Models;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // Second step for users with two-factor sign-in on: after the password (or Google), before the app.
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public class LoginWith2faModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;

        public LoginWith2faModel(SignInManager<ApplicationUser> signInManager)
        {
            _signInManager = signInManager;
        }

        [BindProperty, Required, StringLength(20), Display(Name = "Code")]
        public string Code { get; set; } = string.Empty;

        [BindProperty, Display(Name = "Don't ask again on this browser for 30 days")]
        public bool RememberMachine { get; set; }

        [BindProperty(SupportsGet = true)]
        public bool RememberMe { get; set; }

        [BindProperty(SupportsGet = true)]
        public string? ReturnUrl { get; set; }

        public async Task<IActionResult> OnGetAsync() =>
            await _signInManager.GetTwoFactorAuthenticationUserAsync() == null ? RedirectToPage("./Login") : Page();

        public async Task<IActionResult> OnPostAsync()
        {
            if (await _signInManager.GetTwoFactorAuthenticationUserAsync() == null)
                return RedirectToPage("./Login");
            if (!ModelState.IsValid)
                return Page();

            // Authenticator codes are 6 digits; anything else is tried as a one-time recovery code (format XXXXX-XXXXX).
            var digits = Code.Replace(" ", "").Replace("-", "");
            var result = digits.Length == 6 && digits.All(char.IsDigit)
                ? await _signInManager.TwoFactorAuthenticatorSignInAsync(digits, RememberMe, RememberMachine)
                : await _signInManager.TwoFactorRecoveryCodeSignInAsync(Code.Replace(" ", ""));

            if (result.Succeeded)
                return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : "~/");

            ModelState.AddModelError(string.Empty,
                result.IsLockedOut ? "Too many failed attempts. This account is locked for 15 minutes."
                : result.IsNotAllowed ? "This account or its company has been deactivated."
                : "That code didn't work. Use the current code from your authenticator app, or one of your recovery codes.");
            return Page();
        }
    }
}
