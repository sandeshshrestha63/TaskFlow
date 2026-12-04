using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Controllers
{
    [Authorize(Roles = Roles.CompanyAdmin)]
    public class CompanyAdminController : BaseController
    {
        private readonly UserManager<ApplicationUser> _userManager;

        public CompanyAdminController(AppDbContext context, ICurrentUserServices currentUser, UserManager<ApplicationUser> userManager) : base(currentUser, context)
        {
            _userManager = userManager;
        }

        // Only an Employee of this Admin's own company.
        private async Task<ApplicationUser?> FindOwnEmployeeAsync(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            return user != null && user.CompanyId == CompanyId && await _userManager.IsInRoleAsync(user, Roles.Employee) ? user : null;
        }

        // What one Employee can use; the choices are only the features the SuperAdmin enabled for the company.
        [HttpGet]
        public async Task<IActionResult> EmployeePermissions(string id)
        {
            var employee = await FindOwnEmployeeAsync(id);
            if (employee == null)
                return NotFound();

            ViewBag.Choices = await GetPermissionsAsync(CompanyId, Roles.CompanyAdmin);
            ViewBag.Heading = $"Permissions for {employee.FullName ?? employee.Email}";
            ViewBag.Note = "Choose what this employee can do. Only features enabled for your company are listed.";
            ViewBag.History = await GetPermissionHistoryAsync(CompanyId, employee.Id);
            return View("Permissions", await GetPermissionsAsync(CompanyId, Roles.Employee, employee.Id));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EmployeePermissions(string id, List<string> granted)
        {
            var employee = await FindOwnEmployeeAsync(id);
            if (employee == null)
                return NotFound();

            var companySet = await GetPermissionsAsync(CompanyId, Roles.CompanyAdmin);
            await SavePermissionsAsync(CompanyId, Roles.Employee, (granted ?? new()).Intersect(companySet), employee.Id);

            SuccessMessage($"Permissions saved for {employee.Email}. They apply within a minute.");
            return RedirectToAction("Index", "User");
        }

        // Project member roles: the built-in ones (shared, read-only) plus this company's own.
        [HttpGet]
        public async Task<IActionResult> ProjectRoles() =>
            View(await _db.ProjectRoles.OrderBy(r => r.CompanyId == null ? 0 : 1).ThenBy(r => r.DisplayOrder).ThenBy(r => r.Name).ToListAsync());

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddProjectRole(string name, string? description)
        {
            name = (name ?? string.Empty).Trim();
            if (name.Length is 0 or > 100 || description?.Length > 500)
                ErrorMessage("Give the role a name (up to 100 characters) and an optional description (up to 500).");
            else if (await _db.ProjectRoles.AnyAsync(r => r.Name == name)) // built-in + own roles
                ErrorMessage($"A role named \"{name}\" already exists.");
            else
            {
                _db.ProjectRoles.Add(new ProjectRole { CompanyId = CompanyId, Name = name, Description = description, DisplayOrder = 100, IsActive = true });
                await _db.SaveChangesAsync();
                SuccessMessage($"Role \"{name}\" added.");
            }
            return RedirectToAction(nameof(ProjectRoles));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteProjectRole(int id)
        {
            var role = await _db.ProjectRoles.FirstOrDefaultAsync(r => r.Id == id && r.CompanyId == CompanyId); // own roles only
            if (role == null)
                return NotFound();

            if (await _db.ProjectMembers.AnyAsync(m => m.ProjectRoleId == id))
                ErrorMessage($"\"{role.Name}\" is assigned to project members; change their role first.");
            else
            {
                _db.ProjectRoles.Remove(role);
                await _db.SaveChangesAsync();
                SuccessMessage($"Role \"{role.Name}\" deleted.");
            }
            return RedirectToAction(nameof(ProjectRoles));
        }

        // Own company only: the posted Id and IsActive are ignored (activation is the SuperAdmin's call).
        [HttpGet]
        public async Task<IActionResult> Settings() =>
            View(await _db.Companies.SingleAsync(c => c.Id == CompanyId));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(Company input, List<DayOfWeek> weekendDays, string? timeZoneId)
        {
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);

            string? error = string.IsNullOrWhiteSpace(input.Name) ? "Company name is required."
                : await _db.Companies.AnyAsync(c => c.Name == input.Name && c.Id != CompanyId) ? "A company with this name already exists."
                : null;
            if (error != null)
            {
                ModelState.AddModelError("", error);
                return View(company);
            }

            company.Name = input.Name;
            company.Email = input.Email;
            company.PhoneNumber = input.PhoneNumber;
            company.Address = input.Address;
            company.WeekendDays = string.Join(",", weekendDays.Distinct()); // DayOfWeek binding rejects unknown values
            if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId ?? string.Empty, out _))
                company.TimeZoneId = timeZoneId!; // only zones this server knows; applies to logins within a minute
            Audit(CompanyId, null, "Changed the company settings");
            await _db.SaveChangesAsync();
            SuccessMessage("Company details saved.");
            return RedirectToAction(nameof(Settings));
        }
    }
}
