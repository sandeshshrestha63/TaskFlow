using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskFlow.Models;

namespace TaskFlow.Identity
{
    // Password, two-factor code and Google sign-ins all pass through CanSignInAsync,
    // so a deactivated user or company is refused here once instead of in every login page.
    public class AppSignInManager : SignInManager<ApplicationUser>
    {
        public AppSignInManager(UserManager<ApplicationUser> userManager, IHttpContextAccessor contextAccessor,
            IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory, IOptions<IdentityOptions> optionsAccessor,
            ILogger<SignInManager<ApplicationUser>> logger, IAuthenticationSchemeProvider schemes,
            IUserConfirmation<ApplicationUser> confirmation)
            : base(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
        {
            _contextAccessor = contextAccessor;
        }

        private readonly IHttpContextAccessor _contextAccessor;

        // Also refused: signing in on another company's address (Program.cs puts that company in HttpContext.Items).
        public override async Task<bool> CanSignInAsync(ApplicationUser user) =>
            await base.CanSignInAsync(user)
            && !IsOtherCompanysAddress(user)
            && await UserManager.Users.AnyAsync(u => u.Id == user.Id && u.IsActive && (u.Company == null || u.Company.IsActive));

        // Every sign-in (password, two-factor, Google; also a refresh after changing your own profile) ends here:
        // remember when, for the SuperAdmin's Usage page.
        public override async Task SignInWithClaimsAsync(ApplicationUser user, AuthenticationProperties? authenticationProperties, IEnumerable<System.Security.Claims.Claim> additionalClaims)
        {
            await base.SignInWithClaimsAsync(user, authenticationProperties, additionalClaims);
            user.LastSignInUtc = DateTime.UtcNow;
            await UserManager.UpdateAsync(user);
        }

        // True when the request came in on a company address (lumbini.localhost) and the user isn't in that company.
        public bool IsOtherCompanysAddress(ApplicationUser user) =>
            _contextAccessor.HttpContext?.Items[Company.HostItemKey] is Company hostCompany && user.CompanyId != hostCompany.Id;
    }
}
