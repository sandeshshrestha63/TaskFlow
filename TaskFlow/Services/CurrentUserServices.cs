using Microsoft.AspNetCore.Identity;
using System.Security.Claims;
using TaskFlow.Constants;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class CurrentUserServices : ICurrentUserServices
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserServices(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        private ClaimsPrincipal? User => _httpContextAccessor.HttpContext?.User;

        public bool IsAuthenticated => User?.Identity?.IsAuthenticated ?? false;

        public string? UserId => User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        public string? Email => User?.FindFirst(ClaimTypes.Email)?.Value;
        public string? FullName => User?.FindFirst(CustomClaims.FullName)?.Value;
        public int CompanyId
        {
            get
            {
                var claim = User?.FindFirst(CustomClaims.CompanyId);
                return claim != null ? int.Parse(claim.Value) : 0;
            }
        }
        public int EmployeeId
        {
            get
            {
                var claim = User?.FindFirst(CustomClaims.EmployeeId);
                return claim != null ? int.Parse(claim.Value) : 0;
            }
        }

        public bool IsInRole(string role)
        {
            return User?.IsInRole(role) ?? false;
        }

        public bool IsSuperAdmin => IsInRole(Roles.SuperAdmin);

        public TimeZoneInfo TimeZone => Company.FindTimeZone(User?.FindFirst(CustomClaims.TimeZone)?.Value);
        public DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZone);
        public DateTime Today => Now.Date;
        public DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);
        public bool IsCompanyReadOnly => User?.FindFirst(CustomClaims.Billing)?.Value.StartsWith(nameof(TaskFlow.Helpers.BillingState.Expired)) == true;

        public bool IsViewingAsCompany => IsSuperAdmin && User?.HasClaim(c => c.Type == CustomClaims.ViewAsCompany) == true;
    }
}
