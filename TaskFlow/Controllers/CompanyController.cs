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

        // Usage: which companies really use TaskFlow. People against the plan, projects, tasks created lately (8 weeks, by
        // week), and the last time anyone signed in. Least recently used first, since those need a call.
        public async Task<IActionResult> Usage()
        {
            var now = DateTime.UtcNow;
            var since = now.Date.AddDays(-7 * 8);
            var companies = await _db.Companies.AsNoTracking().Include(c => c.Plan).OrderBy(c => c.Name).ToListAsync();
            // Billing overview: money received this month (per currency), who is overdue or has run out, who renews soon.
            var monthStart = new DateTime(now.Year, now.Month, 1);
            ViewBag.IncomeThisMonth = await _db.Payments.Where(p => p.PaidOn >= monthStart)
                .GroupBy(p => p.Currency).Select(g => new { Currency = g.Key, Total = g.Sum(p => p.Amount) }).ToListAsync();
            var states = companies.Where(c => c.IsActive).Select(c => (Company: c, Billing: c.Billing(c.LocalToday(now)))).ToList();
            ViewBag.Overdue = states.Where(s => s.Billing.State is TaskFlow.Helpers.BillingState.Overdue or TaskFlow.Helpers.BillingState.Expired).Select(s => s.Company.Name).ToList();
            ViewBag.RenewSoon = states.Where(s => s.Billing.State is TaskFlow.Helpers.BillingState.Active or TaskFlow.Helpers.BillingState.Trial
                && s.Billing.Date <= s.Company.LocalToday(now).AddDays(14)).Select(s => $"{s.Company.Name} ({s.Billing.Date:dd MMM})").ToList();
            var people = await _db.Users.Where(u => u.CompanyId != null && u.IsActive).GroupBy(u => u.CompanyId!.Value)
                .Select(g => new { Id = g.Key, Count = g.Count(), LastSignIn = g.Max(u => u.LastSignInUtc) }).ToDictionaryAsync(x => x.Id);
            var projects = await _db.Projects.Where(p => !p.IsDeleted).GroupBy(p => p.CompanyId)
                .Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
            var created = (await _db.EmployeeTasks.Where(t => !t.IsDeleted && t.CreatedDate >= since)
                .Select(t => new { t.CompanyId, t.CreatedDate }).ToListAsync()).ToLookup(t => t.CompanyId);

            var rows = companies.Select(c =>
            {
                var weekly = new int[8];
                foreach (var t in created[c.Id])
                    weekly[Math.Min(7, (int)((t.CreatedDate - since).TotalDays / 7))]++;
                var p = people.GetValueOrDefault(c.Id);
                return (Company: c, People: p?.Count ?? 0, Projects: projects.GetValueOrDefault(c.Id),
                    Last7: created[c.Id].Count(t => t.CreatedDate >= now.AddDays(-7)), Last30: created[c.Id].Count(t => t.CreatedDate >= now.AddDays(-30)),
                    Weekly: weekly, LastSignIn: p?.LastSignIn);
            })
            .OrderBy(r => r.Company.IsActive ? 0 : 1).ThenBy(r => r.LastSignIn ?? DateTime.MinValue).ToList();
            return View(rows);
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

        public async Task<IActionResult> Create()
        {
            await LoadPlansAsync();
            return View();
        }

        // Plans for the company form: the ones on offer, plus the company's own even if it's no longer offered.
        private async Task LoadPlansAsync(int? currentPlanId = null) =>
            ViewBag.Plans = await _db.SubscriptionPlans.Where(p => p.IsActive || p.Id == currentPlanId).OrderBy(p => p.PriceMonthly).ToListAsync();

        // ---- Plans: what TaskFlow sells. ----
        public async Task<IActionResult> Plans([FromServices] IConfiguration configuration)
        {
            ViewBag.DefaultCurrency = configuration["Billing:DefaultCurrency"] ?? "NPR";
            ViewBag.InUse = await _db.Companies.Where(c => c.PlanId != null).GroupBy(c => c.PlanId!.Value).ToDictionaryAsync(g => g.Key, g => g.Count());
            return View(await _db.SubscriptionPlans.OrderBy(p => p.PriceMonthly).ToListAsync());
        }

        // Add (Id 0) or update a plan. Changes apply to every company on it straight away (limits) or at their next payment (price).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SavePlan(SubscriptionPlan input)
        {
            input.Name = (input.Name ?? "").Trim();
            input.Currency = (input.Currency ?? "").Trim().ToUpperInvariant();
            string? error = input.Name.Length is 0 or > 50 ? "Give the plan a name (up to 50 characters)."
                : !System.Text.RegularExpressions.Regex.IsMatch(input.Currency, "^[A-Z]{3}$") ? "The currency is a 3-letter code such as NPR or USD."
                : input.PriceMonthly < 0 || input.PriceYearly < 0 ? "Prices can't be negative."
                : input.MaxPeople is < 1 || input.MaxProjects is < 1 ? "Limits are at least 1, or empty for unlimited."
                : await _db.SubscriptionPlans.AnyAsync(p => p.Name == input.Name && p.Id != input.Id) ? "Another plan already has this name."
                : null;
            if (error != null)
            {
                TempData["error"] = error;
                return RedirectToAction(nameof(Plans));
            }
            var plan = input.Id == 0 ? new SubscriptionPlan() : await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == input.Id);
            if (plan == null)
                return NotFound();
            (plan.Name, plan.MaxPeople, plan.MaxProjects, plan.PriceMonthly, plan.PriceYearly, plan.Currency, plan.IsActive) =
                (input.Name, input.MaxPeople, input.MaxProjects, input.PriceMonthly, input.PriceYearly, input.Currency, input.IsActive);
            if (input.Id == 0)
                _db.SubscriptionPlans.Add(plan);
            await _db.SaveChangesAsync();
            TempData["success"] = $"Plan '{plan.Name}' saved.";
            return RedirectToAction(nameof(Plans));
        }

        // ---- Billing for one company. ----
        public Task<IActionResult> Billing(int id) => BillingPageAsync(id, canManage: true);

        // A payment received outside TaskFlow (bank, eSewa, cash...): moves "paid until" forward by one billing period.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RecordPayment(int id, decimal amount, string? currency, DateTime paidOn, string? method, string? reference)
        {
            var company = await _db.Companies.Include(c => c.Plan).FirstOrDefaultAsync(c => c.Id == id);
            if (company == null)
                return NotFound();
            currency = (currency ?? "").Trim().ToUpperInvariant();
            string? error = company.Plan == null ? "Give the company a plan first (Edit)."
                : amount <= 0 ? "Enter the amount received."
                : !System.Text.RegularExpressions.Regex.IsMatch(currency, "^[A-Z]{3}$") ? "The currency is a 3-letter code such as NPR."
                : string.IsNullOrWhiteSpace(method) ? "Say how it was paid (bank transfer, eSewa, cash...)."
                : paidOn.Date > company.LocalToday(DateTime.UtcNow) ? "The payment date can't be in the future."
                : null;
            if (error != null)
            {
                TempData["error"] = error;
                return RedirectToAction(nameof(Billing), new { id });
            }
            var (from, to) = company.NextPeriod(paidOn);
            var payment = new Payment
            {
                CompanyId = id, Amount = amount, Currency = currency, PaidOn = paidOn.Date, Method = method!.Trim(), Reference = reference?.Trim(),
                PeriodFrom = from, PeriodTo = to, PlanName = company.Plan!.Name, RecordedBy = FullName ?? UserEmail ?? "", CreatedDate = DateTime.UtcNow
            };
            _db.Payments.Add(payment);
            company.PaidUntil = to;
            Audit(id, null, $"{BillingPrefix}Payment of {currency} {amount:#,0.##} received ({payment.Method}) for {from:dd MMM yyyy} – {to:dd MMM yyyy}; paid until {to:dd MMM yyyy}");
            await _db.SaveChangesAsync();
            TempData["success"] = $"Payment recorded. {company.Name} is paid until {to:dd MMM yyyy}.";
            return RedirectToAction(nameof(Billing), new { id });
        }

        // Corrections and goodwill: set the trial end or "paid until" by hand (empty = clear it).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetBillingDates(int id, DateTime? trialEndsOn, DateTime? paidUntil)
        {
            var company = await _db.Companies.FirstOrDefaultAsync(c => c.Id == id);
            if (company == null)
                return NotFound();
            if (company.TrialEndsOn?.Date != trialEndsOn?.Date)
                Audit(id, null, $"{BillingPrefix}Trial end set to {(trialEndsOn is DateTime t ? t.ToString("dd MMM yyyy") : "none")}");
            if (company.PaidUntil?.Date != paidUntil?.Date)
                Audit(id, null, $"{BillingPrefix}Paid until set to {(paidUntil is DateTime p ? p.ToString("dd MMM yyyy") : "none")}");
            (company.TrialEndsOn, company.PaidUntil) = (trialEndsOn?.Date, paidUntil?.Date);
            await _db.SaveChangesAsync();
            TempData["success"] = "Billing dates saved.";
            return RedirectToAction(nameof(Billing), new { id });
        }

        public async Task<IActionResult> Receipt(int id)
        {
            var payment = await _db.Payments.Include(p => p.Company).FirstOrDefaultAsync(p => p.Id == id);
            return payment == null ? NotFound() : View("~/Views/Shared/Receipt.cshtml", payment);
        }

        // A plan given to a company that has no trial and no payment yet starts the 14-day trial.
        private async Task StartTrialIfNewAsync(int companyId)
        {
            var company = await _db.Companies.Include(c => c.Plan).FirstAsync(c => c.Id == companyId);
            if (company.Plan == null || company.TrialEndsOn != null || company.PaidUntil != null)
                return;
            company.TrialEndsOn = company.LocalToday(DateTime.UtcNow).AddDays(Company.TrialDays);
            Audit(companyId, null, $"{BillingPrefix}Trial started on {company.Plan.Name}; it ends {company.TrialEndsOn:dd MMM yyyy}");
            await _db.SaveChangesAsync();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Company company)
        {
            await CheckSubdomainAsync(company);
            if (!ModelState.IsValid)
            {
                await LoadPlansAsync(company.PlanId);
                return View(company);
            }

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
            await StartTrialIfNewAsync(data.Id);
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
            await LoadPlansAsync(company?.PlanId);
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
            {
                await LoadPlansAsync(company.PlanId);
                return View(company);
            }
            Audit(company.Id, null, existingCompany.IsActive == company.IsActive
                ? "Edited the company details"
                : $"Edited the company details and {(company.IsActive ? "reactivated" : "deactivated")} it");
            // Billing changes go on the company's billing timeline.
            string PlanName(int? id) => id == null ? "no plan (unlimited)" : _db.SubscriptionPlans.Where(p => p.Id == id).Select(p => p.Name).FirstOrDefault() ?? "?";
            if (existingCompany.PlanId != company.PlanId)
                Audit(company.Id, null, $"{BillingPrefix}Plan changed from {PlanName(existingCompany.PlanId)} to {PlanName(company.PlanId)}");
            if (existingCompany.BillingCycle != company.BillingCycle)
                Audit(company.Id, null, $"{BillingPrefix}Billing changed to {company.BillingCycle.ToString().ToLower()}");
            if (existingCompany.CustomMaxPeople != company.CustomMaxPeople || existingCompany.CustomMaxProjects != company.CustomMaxProjects)
                Audit(company.Id, null, $"{BillingPrefix}Own limits set to {company.CustomMaxPeople?.ToString() ?? "plan's"} people, {company.CustomMaxProjects?.ToString() ?? "plan's"} projects");
            await _companyService.UpdateCompanyAsync(company);
            await StartTrialIfNewAsync(company.Id);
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
