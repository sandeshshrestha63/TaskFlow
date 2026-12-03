using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Models;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Services;

namespace TaskFlow.Controllers
{
    public abstract class BaseController : Controller
    {
        protected readonly ICurrentUserServices CurrentUser;
        protected readonly AppDbContext _db;
        protected BaseController(ICurrentUserServices currentUser, AppDbContext db)
        {
            CurrentUser = currentUser;
            _db = db;
        }

        protected int CompanyId => CurrentUser.CompanyId;

        protected string? UserId => CurrentUser.UserId;
        protected int EmployeeId => CurrentUser.EmployeeId;

        protected string? UserEmail => CurrentUser.Email;

        protected string? FullName => CurrentUser.FullName;
        protected bool IsSuperAdmin => CurrentUser.IsSuperAdmin;

        protected bool IsCompanyAdmin => CurrentUser.IsInRole(Roles.CompanyAdmin);

        protected bool IsEmployee => CurrentUser.IsInRole(Roles.Employee);

        protected void SuccessMessage(string message)
        {
            TempData["success"] = message;
        }

        protected void ErrorMessage(string message)
        {
            TempData["error"] = message;
        }

        protected Task<List<string>> GetPermissionsAsync(int companyId, string role) =>
            _db.RolePermissions.Where(x => x.CompanyId == companyId && x.Role == role).Select(x => x.Permission).ToListAsync();

        // Makes the saved list for (company, role) match `codes`. Unknown codes are dropped.
        protected async Task SavePermissionsAsync(int companyId, string role, IEnumerable<string> codes)
        {
            var valid = codes.Where(Permissions.All.ContainsKey).Distinct().ToList();
            var existing = await _db.RolePermissions.Where(x => x.CompanyId == companyId && x.Role == role).ToListAsync();

            _db.RolePermissions.RemoveRange(existing.Where(e => !valid.Contains(e.Permission)));
            _db.RolePermissions.AddRange(valid.Except(existing.Select(e => e.Permission))
                .Select(p => new RolePermission { CompanyId = companyId, Role = role, Permission = p }));
            await _db.SaveChangesAsync();
        }
    }
}
