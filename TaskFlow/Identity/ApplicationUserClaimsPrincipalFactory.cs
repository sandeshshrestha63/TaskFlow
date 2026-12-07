using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Identity
{
    public class ApplicationUserClaimsPrincipalFactory : UserClaimsPrincipalFactory<ApplicationUser>
    {
        private readonly AppDbContext _context;
        public ApplicationUserClaimsPrincipalFactory(UserManager<ApplicationUser> userManager,IOptions<IdentityOptions> optionsAccessor,AppDbContext context): base(userManager, optionsAccessor)
        {
            _context = context;
        }

        protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
        {
            var identity = await base.GenerateClaimsAsync(user);

            identity.AddClaim(new Claim(CustomClaims.FullName, user.FullName ?? ""));
            if (!string.IsNullOrEmpty(user.Theme))
                identity.AddClaim(new Claim(CustomClaims.Theme, user.Theme));

            if (user.CompanyId.HasValue)
            {
                identity.AddClaim(new Claim(CustomClaims.CompanyId,user.CompanyId.Value.ToString()));
            }
            var employee = await _context.Employees.FirstOrDefaultAsync(x => x.ApplicationUserId == user.Id);

            if (employee != null)
            {
                identity.AddClaim(new Claim(CustomClaims.EmployeeId,employee.Id.ToString()));
            }
            var roles = await UserManager.GetRolesAsync(user);

            foreach (var role in roles)
            {
                identity.AddClaim(new Claim(ClaimTypes.Role, role));
            }

            // Admins must use two-factor sign-in; until they turn it on, the app only lets them set it up.
            if (Roles.IsAdmin(roles) && !user.TwoFactorEnabled)
                identity.AddClaim(new Claim(CustomClaims.TwoFactorRequired, "true"));

            // Re-run every minute by the security stamp check, so permission changes apply without re-login.
            // Admins get the company's set; Employees get theirs, but only what the company also has.
            var permissionRole = roles.Contains(Roles.CompanyAdmin) ? Roles.CompanyAdmin
                     : roles.Contains(Roles.Employee) ? Roles.Employee : null;
            if (permissionRole != null && user.CompanyId.HasValue)
            {
                var companyId = user.CompanyId.Value;
                var companySet = _context.RolePermissions
                    .Where(x => x.CompanyId == companyId && x.Role == Roles.CompanyAdmin && x.UserId == null)
                    .Select(x => x.Permission);
                var ownUserId = permissionRole == Roles.Employee ? user.Id : null;
                var permissions = await _context.RolePermissions
                    .Where(x => x.CompanyId == companyId && x.Role == permissionRole && x.UserId == ownUserId
                             && companySet.Contains(x.Permission))
                    .Select(x => x.Permission)
                    .ToListAsync();
                foreach (var permission in permissions)
                    identity.AddClaim(new Claim(Permissions.ClaimType, permission));
            }

            // SuperAdmin "view as company": that company's id and only its View permissions.
            // Read-only is enforced in AppDbContext, not just by the missing Manage permissions.
            if (roles.Contains(Roles.SuperAdmin) && user.ViewAsCompanyId is int viewId)
            {
                var companyName = await _context.Companies.Where(c => c.Id == viewId).Select(c => c.Name).FirstOrDefaultAsync();
                if (companyName != null)
                {
                    identity.AddClaim(new Claim(CustomClaims.CompanyId, viewId.ToString()));
                    identity.AddClaim(new Claim(CustomClaims.ViewAsCompany, companyName));
                    var viewPermissions = await _context.RolePermissions
                        .Where(x => x.CompanyId == viewId && x.Role == Roles.CompanyAdmin && x.UserId == null && x.Permission.EndsWith(".View"))
                        .Select(x => x.Permission)
                        .ToListAsync();
                    foreach (var permission in viewPermissions)
                        identity.AddClaim(new Claim(Permissions.ClaimType, permission));
                }
            }

            // The company's time zone travels with the login, so "today" is local without a query per request.
            if (int.TryParse(identity.FindFirst(CustomClaims.CompanyId)?.Value, out var tzCompanyId))
            {
                var company = await _context.Companies.FirstOrDefaultAsync(c => c.Id == tzCompanyId);
                if (!string.IsNullOrWhiteSpace(company?.TimeZoneId))
                    identity.AddClaim(new Claim(CustomClaims.TimeZone, company.TimeZoneId));
                if (company?.LogoFile != null)
                {
                    identity.AddClaim(new Claim(CustomClaims.CompanyLogo, company.LogoFile)); // the sidebar logo and name, without a query per page
                    identity.AddClaim(new Claim(CustomClaims.CompanyName, company.Name));
                }
                // Subscription state for the banner and read-only mode; re-checked every minute like the rest of the login,
                // so a recorded payment unlocks the company within a minute.
                if (company != null && company.Billing(company.LocalToday(DateTime.UtcNow)) is var (state, date) && state != TaskFlow.Helpers.BillingState.None)
                    identity.AddClaim(new Claim(CustomClaims.Billing, $"{state}|{date:yyyy-MM-dd}"));
            }
            return identity;
        }
    }
}
