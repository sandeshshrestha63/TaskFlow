using Microsoft.AspNetCore.Authorization;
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
        public CompanyAdminController(AppDbContext context, ICurrentUserServices currentUser) : base(currentUser, context)
        {
        }

        // What this company's Employees can use; the choices are only what the SuperAdmin allowed the company.
        [HttpGet]
        public async Task<IActionResult> Permissions()
        {
            ViewBag.Choices = await GetPermissionsAsync(CompanyId, Roles.CompanyAdmin);
            ViewBag.Heading = "Employee permissions";
            ViewBag.Note = "Choose what Employees in your company can do. Only features enabled for your company are listed.";
            return View(await GetPermissionsAsync(CompanyId, Roles.Employee));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Permissions(List<string> granted)
        {
            var companySet = await GetPermissionsAsync(CompanyId, Roles.CompanyAdmin);
            await SavePermissionsAsync(CompanyId, Roles.Employee, (granted ?? new()).Intersect(companySet));

            SuccessMessage("Employee permissions saved. They apply within a minute.");
            return RedirectToAction(nameof(Permissions));
        }

        // Own company only: the posted Id and IsActive are ignored (activation is the SuperAdmin's call).
        [HttpGet]
        public async Task<IActionResult> Settings() =>
            View(await _db.Companies.SingleAsync(c => c.Id == CompanyId));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(Company input)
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
            await _db.SaveChangesAsync();
            SuccessMessage("Company details saved.");
            return RedirectToAction(nameof(Settings));
        }
    }
}
