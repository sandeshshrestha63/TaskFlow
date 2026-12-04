using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.ViewModels;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Policies.CompanyAccess)]
    public class EmployeeController : BaseController
    {
        private readonly EmployeeService _employeeService;

        public EmployeeController(AppDbContext context,ICurrentUserServices currentUser,EmployeeService employeeService): base(currentUser,context)
        {
            _employeeService = employeeService;
        }
        public async Task<IActionResult> Index()
        {
            var CompanyId = CurrentUser.CompanyId;
            var employees = await _employeeService.GetAllEmployees(CompanyId);
            return View(employees);
        }

        // New employees are added through User/Create, which also creates their login;
        // removing one is Users → Deactivate, which keeps their task history.

        public async Task<IActionResult> Edit(int id)
        {
            var employee = await _employeeService.GetEmployeeById(id);
            if (employee == null)
                return NotFound();

            return View(new EmployeeViewModel
            {
                Id = employee.Id,
                FirstName = employee.FirstName,
                LastName = employee.LastName,
                Email = employee.Email
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EmployeeViewModel employee,
            [FromServices] Microsoft.AspNetCore.Identity.UserManager<ApplicationUser> userManager,
            [FromServices] Microsoft.AspNetCore.Identity.SignInManager<ApplicationUser> signInManager)
        {
            if (!ModelState.IsValid)
                return View(employee);

            var before = await _employeeService.GetEmployeeById(employee.Id);
            var (oldName, oldEmail) = before == null ? ("", "") : ($"{before.FirstName} {before.LastName}", before.Email);
            var error = await _employeeService.UpdateEmployee(employee.Id, employee.FirstName, employee.LastName, employee.Email);
            if (error != null)
            {
                ModelState.AddModelError(nameof(employee.Email), error);
                return View(employee);
            }

            var changes = new List<string>();
            if (oldName != $"{employee.FirstName} {employee.LastName}")
                changes.Add($"Renamed {oldName} to {employee.FirstName} {employee.LastName}");
            if (!string.Equals(oldEmail, employee.Email.Trim(), StringComparison.OrdinalIgnoreCase))
                changes.Add($"Changed the email {oldEmail} to {employee.Email.Trim()}");
            if (before != null && changes.Count > 0)
            {
                Audit(before.CompanyId, before.ApplicationUserId, string.Join("; ", changes));
                await _db.SaveChangesAsync();
            }

            // An admin who changed their own email stays logged in (the change ends the person's other sessions).
            var me = await userManager.GetUserAsync(User);
            if (me != null && string.Equals(me.Email, employee.Email.Trim(), StringComparison.OrdinalIgnoreCase))
                await signInManager.RefreshSignInAsync(me);

            TempData["success"] = "Employee updated successfully";
            return RedirectToAction(nameof(Index));
        }

    }
}
