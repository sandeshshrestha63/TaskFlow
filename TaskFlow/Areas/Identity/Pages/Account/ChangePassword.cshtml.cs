using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TaskFlow.Models;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // Logged-in users change their own password (login required by the global policy).
    public class ChangePasswordModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public ChangePasswordModel(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
        {
            _userManager = userManager;
            _signInManager = signInManager;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public class InputModel
        {
            [Required, DataType(DataType.Password), Display(Name = "Current password")]
            public string OldPassword { get; set; } = string.Empty;

            [Required, DataType(DataType.Password), Display(Name = "New password")]
            public string NewPassword { get; set; } = string.Empty;

            [DataType(DataType.Password), Display(Name = "Confirm new password")]
            [Compare(nameof(NewPassword), ErrorMessage = "The new passwords don't match.")]
            public string ConfirmPassword { get; set; } = string.Empty;
        }

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var result = await _userManager.ChangePasswordAsync(user, Input.OldPassword, Input.NewPassword);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                return Page();
            }

            // Changing the password rotates the security stamp; re-sign in so this browser stays logged in.
            await _signInManager.RefreshSignInAsync(user);
            TempData["success"] = "Your password has been changed.";
            return RedirectToPage();
        }
    }
}
