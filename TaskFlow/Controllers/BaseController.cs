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

        // userId = null: the company's own set; userId = an employee: that employee's set.
        protected Task<List<string>> GetPermissionsAsync(int companyId, string role, string? userId = null) =>
            _db.RolePermissions.Where(x => x.CompanyId == companyId && x.Role == role && x.UserId == userId)
                .Select(x => x.Permission).ToListAsync();

        // Makes the saved list for (company, role, user) match `codes`. Unknown codes are dropped.
        protected async Task SavePermissionsAsync(int companyId, string role, IEnumerable<string> codes, string? userId = null)
        {
            var valid = codes.Where(Permissions.All.ContainsKey).Distinct().ToList();
            var existing = await _db.RolePermissions
                .Where(x => x.CompanyId == companyId && x.Role == role && x.UserId == userId).ToListAsync();

            var removed = existing.Where(e => !valid.Contains(e.Permission)).ToList();
            var added = valid.Except(existing.Select(e => e.Permission)).ToList();

            _db.RolePermissions.RemoveRange(removed);
            _db.RolePermissions.AddRange(added
                .Select(p => new RolePermission { CompanyId = companyId, Role = role, UserId = userId, Permission = p }));

            // Audit trail shown on the Permissions pages: who changed what, when.
            if (added.Any() || removed.Any())
            {
                var parts = new List<string>();
                if (added.Any()) parts.Add("Allowed " + string.Join(", ", added.Select(p => Permissions.All.GetValueOrDefault(p, p))));
                if (removed.Any()) parts.Add("Removed " + string.Join(", ", removed.Select(p => Permissions.All.GetValueOrDefault(p.Permission, p.Permission))));
                Audit(companyId, userId, string.Join("; ", parts));
            }
            await _db.SaveChangesAsync();
        }

        // Records an admin action in the company's audit log (Audit log page; a person's entries also show on their
        // Permissions page). Saved with the action's own SaveChanges. targetUserId = the person it was done to, if any.
        protected void Audit(int companyId, string? targetUserId, string change) =>
            _db.PermissionChangeLogs.Add(new PermissionChangeLog
            {
                CompanyId = companyId,
                TargetUserId = targetUserId,
                ChangedBy = string.IsNullOrWhiteSpace(FullName) ? UserEmail ?? "Unknown" : FullName,
                Change = change
            });

        protected Task<List<PermissionChangeLog>> GetPermissionHistoryAsync(int companyId, string? userId = null) =>
            _db.PermissionChangeLogs.Where(x => x.CompanyId == companyId && x.TargetUserId == userId)
                .OrderByDescending(x => x.CreatedDate).Take(20).ToListAsync();
    }
}
