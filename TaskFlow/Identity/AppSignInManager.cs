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
        }

        public override async Task<bool> CanSignInAsync(ApplicationUser user) =>
            await base.CanSignInAsync(user)
            && await UserManager.Users.AnyAsync(u => u.Id == user.Id && u.IsActive && (u.Company == null || u.Company.IsActive));
    }
}
