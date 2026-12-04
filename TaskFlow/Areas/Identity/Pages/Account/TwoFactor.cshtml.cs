using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using QRCoder;
using TaskFlow.Models;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // Each logged-in user turns two-factor sign-in (authenticator app) on or off for themselves.
    public class TwoFactorModel : PageModel
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public TwoFactorModel(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager)
        {
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public bool Enabled { get; private set; }
        // Admins must keep it on (see the check in Program.cs); an admin's password reset is the way back after a lost phone.
        public bool Required => User.IsInRole(TaskFlow.Constants.Roles.SuperAdmin) || User.IsInRole(TaskFlow.Constants.Roles.CompanyAdmin);
        public int RecoveryCodesLeft { get; private set; }
        public string? SharedKey { get; private set; }
        public string? QrCodeDataUri { get; private set; }
        // Shown once, right after they are generated.
        public IEnumerable<string>? RecoveryCodes { get; private set; }

        [BindProperty]
        public string? Code { get; set; }

        [BindProperty]
        public string? Password { get; set; }

        public async Task<IActionResult> OnGetAsync() => await LoadAsync() ? Page() : Challenge();

        public async Task<IActionResult> OnPostEnableAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return Challenge();

            var code = (Code ?? "").Replace(" ", "").Replace("-", "");
            if (!await _userManager.VerifyTwoFactorTokenAsync(user, _userManager.Options.Tokens.AuthenticatorTokenProvider, code))
            {
                ModelState.AddModelError(nameof(Code), "That code didn't match. Enter the code the app shows right now.");
                await LoadAsync();
                return Page();
            }

            await _userManager.SetTwoFactorEnabledAsync(user, true);
            RecoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            // The changes above rotate the security stamp; keep this browser signed in.
            await _signInManager.RefreshSignInAsync(user);
            await LoadAsync();
            return Page();
        }

        public async Task<IActionResult> OnPostDisableAsync()
        {
            if (Required)
                return Forbid();
            var user = await PasswordConfirmedUserAsync();
            if (user == null)
                return await LoadAsync() ? Page() : Challenge();

            await _userManager.SetTwoFactorEnabledAsync(user, false);
            await _userManager.ResetAuthenticatorKeyAsync(user); // turning it on again needs a fresh QR code
            await _signInManager.ForgetTwoFactorClientAsync();
            await _signInManager.RefreshSignInAsync(user);
            TempData["success"] = "Two-factor sign-in is off.";
            return RedirectToPage();
        }

        public async Task<IActionResult> OnPostRecoveryCodesAsync()
        {
            var user = await PasswordConfirmedUserAsync();
            if (user != null)
                RecoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            return await LoadAsync() ? Page() : Challenge();
        }

        // Turning protection off or replacing recovery codes needs the password, not just an open browser.
        private async Task<ApplicationUser?> PasswordConfirmedUserAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user != null && await _userManager.CheckPasswordAsync(user, Password ?? ""))
                return user;
            ModelState.AddModelError(nameof(Password), "That password isn't right.");
            return null;
        }

        private async Task<bool> LoadAsync()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
                return false;

            Enabled = await _userManager.GetTwoFactorEnabledAsync(user);
            if (Enabled)
            {
                RecoveryCodesLeft = await _userManager.CountRecoveryCodesAsync(user);
                return true;
            }

            var key = await _userManager.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrEmpty(key))
            {
                await _userManager.ResetAuthenticatorKeyAsync(user);
                await _signInManager.RefreshSignInAsync(user);
                key = (await _userManager.GetAuthenticatorKeyAsync(user))!;
            }

            SharedKey = string.Join(" ", key.Chunk(4).Select(c => new string(c))).ToLowerInvariant();
            var uri = $"otpauth://totp/TaskFlow:{Uri.EscapeDataString(user.Email!)}?secret={key}&issuer=TaskFlow&digits=6";
            QrCodeDataUri = "data:image/png;base64," + Convert.ToBase64String(PngByteQRCodeHelper.GetQRCode(uri, QRCodeGenerator.ECCLevel.Q, 5));
            return true;
        }
    }
}
