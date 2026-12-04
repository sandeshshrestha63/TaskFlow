using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using TaskFlow.Models;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // Opened from the emailed link (code + email in the query string).
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("auth")]
    public class ResetPasswordModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;

        public ResetPasswordModel(UserManager<ApplicationUser> userManager)
        {
            _userManager = userManager;
        }

        [BindProperty(SupportsGet = true)]
        public string Code { get; set; } = string.Empty;

        [BindProperty(SupportsGet = true)]
        public string Email { get; set; } = string.Empty;

        [BindProperty, Required, DataType(DataType.Password), Display(Name = "New password")]
        public string Password { get; set; } = string.Empty;

        [BindProperty, DataType(DataType.Password), Display(Name = "Confirm new password")]
        [Compare(nameof(Password), ErrorMessage = "The new passwords don't match.")]
        public string ConfirmPassword { get; set; } = string.Empty;

        public bool Done { get; private set; }

        public IActionResult OnGet() => string.IsNullOrEmpty(Code) || string.IsNullOrEmpty(Email) ? BadRequest() : Page();

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var user = await _userManager.FindByEmailAsync(Email);
            string token;
            try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(Code)); }
            catch (FormatException) { token = string.Empty; }

            var result = user == null
                ? IdentityResult.Failed(new IdentityError { Description = "This reset link is invalid or has expired." })
                : await _userManager.ResetPasswordAsync(user, token, Password);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Code == "InvalidToken" ? "This reset link is invalid or has expired." : error.Description);
                return Page();
            }

            await _userManager.SetLockoutEndDateAsync(user!, null);
            Done = true;
            return Page();
        }
    }
}
