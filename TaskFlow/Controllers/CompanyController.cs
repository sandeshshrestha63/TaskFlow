using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Policies.SuperAdminOnly)]
    public class CompanyController : BaseController
    {
        private readonly ICompanyService _companyService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;

        public CompanyController(AppDbContext context, ICurrentUserServices currentUser, ICompanyService companyService,
            UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager) : base(currentUser, context)
        {
            _companyService = companyService;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        // Read-only "view as company" for support: stored on the SuperAdmin's login, applied through its claims.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ViewAs(int id)
        {
            if (await _companyService.GetCompanyByIdAsync(id) == null)
                return NotFound();
            Audit(id, null, "Opened the company read-only (View as)"); // saved with the login update below
            await SetViewAsAsync(id);
            return RedirectToAction("Index", "Project");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> StopViewAs()
        {
            await SetViewAsAsync(null);
            return RedirectToAction(nameof(Index));
        }

        private async Task SetViewAsAsync(int? companyId)
        {
            var user = (await _userManager.GetUserAsync(User))!;
            user.ViewAsCompanyId = companyId;
            await _userManager.UpdateAsync(user);
            await _signInManager.RefreshSignInAsync(user); // new claims now, not after the next refresh
        }

        public async Task<IActionResult> Index()
        {
            var companies = await _companyService.GetAllCompaniesAsync();

            // Per-company counts, keyed by company id (SuperAdmin sees all companies, no filter).
            ViewBag.Users = await _db.Users.Where(u => u.CompanyId != null)
                .GroupBy(u => u.CompanyId!.Value).ToDictionaryAsync(g => g.Key, g => g.Count());
            ViewBag.Projects = await _db.Projects.Where(p => !p.IsDeleted)
                .GroupBy(p => p.CompanyId).ToDictionaryAsync(g => g.Key, g => g.Count());
            ViewBag.Tasks = await _db.EmployeeTasks.Where(t => !t.IsDeleted)
                .GroupBy(t => t.CompanyId).ToDictionaryAsync(g => g.Key, g => g.Count());
            ViewBag.LastActivity = await _db.TaskActivities
                .GroupBy(a => a.CompanyId).ToDictionaryAsync(g => g.Key, g => g.Max(a => a.CreatedDate));

            return View(companies);
        }

        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Company company)
        {
            await CheckSubdomainAsync(company);
            if (!ModelState.IsValid)
                return View(company);

            // Company and its default statuses/priorities are saved together or not at all.
            await using var transaction = await _db.Database.BeginTransactionAsync();
            Company data;
            try
            {
                data = await _companyService.AddCompanyAsyc(company);
            }
            catch (TaskFlow.Exceptions.ValidationException ex)
            {
                ModelState.AddModelError("", ex.Message);
                return View(company);
            }
            Audit(data.Id, null, $"Created the company {data.Name}"); // saved with the defaults below
            await CreateDefaultTaskStatuses(data.Id);
            await transaction.CommitAsync();

            TempData["success"] = "Company saved. Now create its first Admin.";
            return RedirectToAction("Create", "User", new { id = data.Id });
        }
        // Web address (subdomain): stored lowercase, empty = none; must be valid and not used by another company.
        private async Task CheckSubdomainAsync(Company company)
        {
            company.Subdomain = string.IsNullOrWhiteSpace(company.Subdomain) ? null : company.Subdomain.Trim().ToLowerInvariant();
            if (company.Subdomain == null)
                return;
            if (!Company.IsValidSubdomain(company.Subdomain))
                ModelState.AddModelError(nameof(company.Subdomain),
                    "Use 1-30 lowercase letters, numbers or dashes (not at the start or end), and not a reserved word such as www or admin.");
            else if (await _db.Companies.AnyAsync(c => c.Subdomain == company.Subdomain && c.Id != company.Id))
                ModelState.AddModelError(nameof(company.Subdomain), "Another company already uses this address.");
        }

        private async Task CreateDefaultTaskStatuses(int companyId)
        {
            var statuses = new List<EmployeeTaskStatus>
            {
                new() { CompanyId = companyId, Name = "Pending", DisplayOrder = 1, IsActive = true, IsSystem = true, IsDefault = true, ColorCode ="#6C757D" },
                new() { CompanyId = companyId, Name = "In Progress", DisplayOrder = 2, IsActive = true, IsSystem = true, ColorCode ="#F59E0B" },
                new() { CompanyId = companyId, Name = "On Hold", DisplayOrder = 3, IsActive = true, IsSystem = true, ColorCode ="#885E3C" },
                new() { CompanyId = companyId, Name = "Completed", DisplayOrder = 4, IsActive = true, IsSystem = true, ColorCode ="#198754" },
                new() { CompanyId = companyId, Name = "Cancelled", DisplayOrder = 5, IsActive = true, IsSystem = true , ColorCode = "#495057"}
            };

            _db.EmployeeTaskStatus.AddRange(statuses);

            var priorities = new List<EmployeeTaskPriority>
            {
                new() { CompanyId = companyId, Name = "Low", DisplayOrder = 1, IsDefault = false, IsSystem = true, IsActive = true, ColorCode ="#198754" },
                new() { CompanyId = companyId,Name = "Medium", DisplayOrder = 2, IsDefault = true, IsSystem = true, IsActive = true, ColorCode ="#FFC107" },
                new() { CompanyId = companyId, Name = "High", DisplayOrder = 3, IsDefault = false, IsSystem = true, IsActive = true,ColorCode ="#FD7E14" },
                new() { CompanyId = companyId, Name = "Critical", DisplayOrder = 4, IsDefault = false, IsSystem = true, IsActive = true,ColorCode ="#DC3545" }
            };

            _db.TaskPriorities.AddRange(priorities);

            // A new company can use every feature; each employee gets their own defaults when created.
            _db.RolePermissions.AddRange(TaskFlow.Constants.Permissions.All.Keys
                .Select(p => new RolePermission { CompanyId = companyId, Role = Roles.CompanyAdmin, Permission = p }));

            await _db.SaveChangesAsync();
        }

        public async Task<IActionResult> Edit(int id)
        {
            var company = await _companyService.GetCompanyByIdAsync(id);
            return View(company);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(Company company)
        {
            var existingCompany = await _companyService.GetCompanyByIdAsync(company.Id);
            if (existingCompany == null)
            {
                return NotFound();
            }
            await CheckSubdomainAsync(company);
            if (!ModelState.IsValid)
                return View(company);
            Audit(company.Id, null, existingCompany.IsActive == company.IsActive
                ? "Edited the company details"
                : $"Edited the company details and {(company.IsActive ? "reactivated" : "deactivated")} it");
            await _companyService.UpdateCompanyAsync(company);
            TempData["success"] = "Company updated successfully!";
            return RedirectToAction("Index");
        }

        // What this company can use. Its Employees can never have more than this.
        [HttpGet]
        public async Task<IActionResult> Permissions(int id)
        {
            var company = await _companyService.GetCompanyByIdAsync(id);
            if (company == null)
                return NotFound();

            ViewBag.Choices = TaskFlow.Constants.Permissions.All.Keys;
            ViewBag.Heading = $"Features for {company.Name}";
            ViewBag.Note = "Choose what this company can use. Its Admin decides which of these its Employees get.";
            ViewBag.History = await GetPermissionHistoryAsync(id);
            return View(await GetPermissionsAsync(id, Roles.CompanyAdmin));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Permissions(int id, List<string> granted)
        {
            if (await _companyService.GetCompanyByIdAsync(id) == null)
                return NotFound();

            await SavePermissionsAsync(id, Roles.CompanyAdmin, granted ?? new());
            TempData["success"] = "Company features saved. They apply to its users within a minute.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Deactivate(int id)
        {
            Audit(id, null, "Deactivated the company");
            await _companyService.DeactivateCompanyAsync(id);
            TempData["success"] = "Company deactivated. Its users have been logged out.";
            return RedirectToAction("Index");
        }
    }
}
