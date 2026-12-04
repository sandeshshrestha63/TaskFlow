using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.ViewModels;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Policies.CompanyAccess)]
    public class UserController : BaseController
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly AppDbContext _context;
        public UserController(UserManager<ApplicationUser> userManager,AppDbContext context,ICurrentUserServices currentUser) : base(currentUser,context)
        {
            _userManager = userManager;
            _context = context;
        }

        public async Task<IActionResult> Index(int page = 1)
        {
            // Company filter and paging in the database; roles are then looked up only for this page.
            var query = _context.Users.Include(x => x.Company).AsQueryable();
            if (IsCompanyAdmin)
            {
                query = query.Where(a => a.CompanyId == CompanyId);
            }

            const int pageSize = 25;
            int totalPages = Math.Max(1, (int)Math.Ceiling(await query.CountAsync() / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.Paging = (page, totalPages);

            var users = await query.OrderBy(x => x.Email).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();

            var model = new List<UserViewModel>();
            foreach (var user in users)
            {
                var roles = await _userManager.GetRolesAsync(user);

                model.Add(new UserViewModel
                {
                    Id = user.Id,
                    FirstName = user.FullName?.Split(" ").FirstOrDefault(),
                    LastName = user.FullName?.Split(" ").LastOrDefault(),
                    Email = user.Email,
                    CompanyName = user.Company?.Name,
                    Role = roles.FirstOrDefault(),
                    IsActive = user.IsActive,
                    CreatedAt = user.CreatedAt
                });
            }
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(string id)
        {
            var user = await FindManageableUserAsync(id);
            if (user == null)
                return NotFound();

            user.IsActive = !user.IsActive;
            // Saves the user and invalidates their login, so a deactivated user is out within a minute.
            await _userManager.UpdateSecurityStampAsync(user);

            SuccessMessage(user.IsActive ? $"{user.Email} activated." : $"{user.Email} deactivated and logged out.");
            return RedirectToAction(nameof(Index));
        }

        // No email yet, so an admin sets a temporary password for a user who forgot theirs.
        private async Task<ApplicationUser?> FindManageableUserAsync(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            return user == null || user.Id == UserId || (IsCompanyAdmin && user.CompanyId != CompanyId) ? null : user;
        }

        [HttpGet]
        public async Task<IActionResult> ResetPassword(string id)
        {
            var user = await FindManageableUserAsync(id);
            if (user == null)
                return NotFound();

            ViewBag.Email = user.Email;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(string id, string newPassword)
        {
            var user = await FindManageableUserAsync(id);
            if (user == null)
                return NotFound();

            // The token flow applies the password rules and rotates the security stamp (other sessions end).
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, newPassword ?? string.Empty);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError(string.Empty, error.Description);
                ViewBag.Email = user.Email;
                return View();
            }

            await _userManager.SetLockoutEndDateAsync(user, null);
            SuccessMessage($"Password reset for {user.Email}. Give them the new password and ask them to change it.");
            return RedirectToAction(nameof(Index));
        }

        public IActionResult Create(int Id)
        {
            var model = new UserViewModel
            {
                CompanyId = Id,
                Role = Roles.CompanyAdmin // default for this flow
            };
            if(IsCompanyAdmin)
            {
                model.Role = Roles.Employee;
                model.CompanyId = CompanyId;
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Policies.CompanyAccess)]
        public async Task<IActionResult> Create(UserViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Company admins can only add employees to their own company; never trust these from the form.
            if (IsCompanyAdmin)
            {
                model.CompanyId = CompanyId;
                model.Role = Roles.Employee;
            }

            var user = new ApplicationUser
            {
                UserName = model.Email,
                Email = model.Email,
                FullName = model.FirstName + " " + model.LastName ,
                CompanyId = model.CompanyId,
                IsActive = true
            };

            var result = await _userManager.CreateAsync(user, model.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("", error.Description);

                return View(model);
            }

            var employee = new Employee
            {
                FirstName = model.FirstName,
                LastName = model.LastName,
                Email = model.Email,
                CompanyId = model.CompanyId.Value,
                CreatedAt = DateTime.UtcNow,
                ApplicationUserId = user.Id,
            };
            _context.Employees.Add(employee);
            _context.SaveChanges();
            await _userManager.AddToRoleAsync(user, model.Role);

            if (model.Role == Roles.Employee)
            {
                // New employees start with the defaults, limited to what the company can use.
                var companySet = await GetPermissionsAsync(user.CompanyId!.Value, Roles.CompanyAdmin);
                await SavePermissionsAsync(user.CompanyId.Value, Roles.Employee,
                    Permissions.EmployeeDefaults.Intersect(companySet), user.Id);
            }
            SuccessMessage("Company Admin Created successfully");
            return RedirectToAction("Index", "User");
        }
    }
}
