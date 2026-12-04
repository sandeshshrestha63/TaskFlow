using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TaskFlow.Models;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // "Continue with Google". Admins create accounts, so Google only signs in existing users:
    // the first time, the Google account is linked to the TaskFlow user with the same Google-verified email.
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public class ExternalLoginModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;

        public ExternalLoginModel(SignInManager<ApplicationUser> signInManager, UserManager<ApplicationUser> userManager)
        {
            _signInManager = signInManager;
            _userManager = userManager;
        }

        public IActionResult OnGet() => RedirectToPage("./Login");

        public async Task<IActionResult> OnPostAsync(string provider, string? returnUrl = null)
        {
            if (!(await _signInManager.GetExternalAuthenticationSchemesAsync()).Any(s => s.Name == provider))
                return RedirectToPage("./Login");

            var redirectUrl = Url.Page("./ExternalLogin", "Callback", new { returnUrl });
            return new ChallengeResult(provider, _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl));
        }

        public async Task<IActionResult> OnGetCallbackAsync(string? returnUrl = null, string? remoteError = null)
        {
            // remoteError comes from the query string, so it isn't shown to the user.
            var info = remoteError == null ? await _signInManager.GetExternalLoginInfoAsync() : null;
            if (info == null)
                return Fail("Google sign-in didn't complete. Try again.");

            var result = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);

            if (!result.Succeeded && !result.RequiresTwoFactor && !result.IsLockedOut && !result.IsNotAllowed)
            {
                // Not linked yet: link only to an existing user, and only by an address Google has verified.
                var email = info.Principal.FindFirstValue(ClaimTypes.Email);
                var verified = string.Equals(info.Principal.FindFirstValue("email_verified"), "true", StringComparison.OrdinalIgnoreCase);
                var user = verified && email != null ? await _userManager.FindByEmailAsync(email) : null;
                if (user == null)
                    return Fail("No TaskFlow account uses this Google address. Log in with your password, or ask your admin to add you.");

                var linked = await _userManager.AddLoginAsync(user, info);
                if (!linked.Succeeded)
                    return Fail("This Google account couldn't be linked. Log in with your password.");

                result = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);
            }

            if (result.Succeeded)
                return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "~/");
            if (result.RequiresTwoFactor)
                return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = false });
            return Fail(result.IsLockedOut
                ? "Too many failed attempts. This account is locked for 15 minutes."
                : "This account or its company has been deactivated.");
        }

        private IActionResult Fail(string message)
        {
            TempData["ErrorMessage"] = message; // shown by the login page
            return RedirectToPage("./Login");
        }
    }
}
