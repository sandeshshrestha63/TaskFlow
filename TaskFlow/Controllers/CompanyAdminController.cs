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

        // Own company only: the posted Id and IsActive are ignored (activation is the SuperAdmin's call).
        [HttpGet]
        public async Task<IActionResult> Settings() =>
            View(await _db.Companies.SingleAsync(c => c.Id == CompanyId));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(Company input, List<DayOfWeek> weekendDays)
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
            await _db.SaveChangesAsync();
            SuccessMessage("Company details saved.");
            return RedirectToAction(nameof(Settings));
        }
    }
}
