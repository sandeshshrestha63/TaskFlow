using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;
using TaskFlow.Services;

namespace TaskFlow.Areas.Identity.Pages.Account
{
    // A new company signs itself up: the company (with the usual defaults), its first admin, and a free trial of the sign-up
    // plan. Off unless App:AllowSignup is true; only on the main address; 5 sign-ups an hour per IP ("signup" limit).
    [AllowAnonymous]
    [Microsoft.AspNetCore.RateLimiting.EnableRateLimiting("signup")]
    public class SignupModel : PageModel
    {
        private readonly AppDbContext _db;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IConfiguration _config;

        public SignupModel(AppDbContext db, UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager, IConfiguration config)
        {
            (_db, _userManager, _signInManager, _config) = (db, userManager, signInManager, config);
        }

        public class InputModel
        {
            [Required(ErrorMessage = "Enter your company's name."), StringLength(100)]
            public string CompanyName { get; set; } = "";
            [Required(ErrorMessage = "Enter your first name."), StringLength(50)]
            public string FirstName { get; set; } = "";
            [Required(ErrorMessage = "Enter your last name."), StringLength(50)]
            public string LastName { get; set; } = "";
            [Required(ErrorMessage = "Enter your email."), EmailAddress, StringLength(256)]
            public string Email { get; set; } = "";
            [Required(ErrorMessage = "Choose a password."), DataType(DataType.Password)]
            public string Password { get; set; } = "";
            [Compare(nameof(Password), ErrorMessage = "The passwords don't match."), DataType(DataType.Password)]
            public string ConfirmPassword { get; set; } = "";
            // Hidden from people; bots fill it in.
            public string? Website { get; set; }
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public SubscriptionPlan Plan { get; private set; } = null!;

        // The plan new companies try: Billing:SignupPlan by name, else the cheapest offered plan. None = sign-up unavailable.
        public static async Task<SubscriptionPlan?> SignupPlanAsync(AppDbContext db, IConfiguration config)
        {
            var plans = db.SubscriptionPlans.Where(p => p.IsActive);
            return config["Billing:SignupPlan"] is string name && await plans.FirstOrDefaultAsync(p => p.Name == name) is { } named
                ? named : (await plans.ToListAsync()).OrderBy(p => p.PriceMonthly).FirstOrDefault();   // few plans; sorted here
        }

        private async Task<bool> AvailableAsync()
        {
            if (!_config.GetValue<bool>("App:AllowSignup") || HttpContext.Items[Company.HostItemKey] != null)
                return false;
            Plan = (await SignupPlanAsync(_db, _config))!;
            return Plan != null;
        }

        public async Task<IActionResult> OnGetAsync()
        {
            if (!await AvailableAsync())
                return NotFound();
            if (User.Identity?.IsAuthenticated == true)
                return Redirect("~/");
            return Page();
        }

        public async Task<IActionResult> OnPostAsync([FromServices] IEmailSender email)
        {
            if (!await AvailableAsync())
                return NotFound();
            if (!string.IsNullOrEmpty(Input.Website))
                return RedirectToPage("./Login");   // a bot: say nothing useful
            Input.CompanyName = Input.CompanyName.Trim();
            Input.Email = Input.Email.Trim();
            if (!ModelState.IsValid)
                return Page();
            if (await _db.Companies.AnyAsync(c => c.Name == Input.CompanyName))
                ModelState.AddModelError("Input.CompanyName", "A company with this name already uses TaskFlow. Add something to tell yours apart, such as your city.");
            if (await _userManager.FindByEmailAsync(Input.Email) != null)
                ModelState.AddModelError("Input.Email", "This email already has a TaskFlow account. Sign in instead, or use another email.");
            if (!ModelState.IsValid)
                return Page();

            // Company, defaults, admin and trial are saved together or not at all.
            await using var transaction = await _db.Database.BeginTransactionAsync();
            var company = new Company { Name = Input.CompanyName, Email = Input.Email, PlanId = Plan.Id };
            _db.Companies.Add(company);
            await _db.SaveChangesAsync();
            CompanyService.AddDefaults(_db, company.Id);
            company.TrialEndsOn = company.LocalToday(DateTime.UtcNow).AddDays(Company.TrialDays);
            var user = new ApplicationUser
            {
                UserName = Input.Email, Email = Input.Email, FullName = $"{Input.FirstName.Trim()} {Input.LastName.Trim()}", CompanyId = company.Id, IsActive = true
            };
            var result = await _userManager.CreateAsync(user, Input.Password);
            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("Input.Password", error.Description);
                return Page();   // the transaction rolls back when disposed
            }
            await _userManager.AddToRoleAsync(user, TaskFlow.Constants.Roles.CompanyAdmin);
            _db.Employees.Add(new Employee
            {
                CompanyId = company.Id, FirstName = Input.FirstName.Trim(), LastName = Input.LastName.Trim(), Email = Input.Email, ApplicationUserId = user.Id
            });
            _db.PermissionChangeLogs.AddRange(
                new PermissionChangeLog { CompanyId = company.Id, ChangedBy = user.FullName, Change = $"Created the company {company.Name} (signed up)" },
                new PermissionChangeLog { CompanyId = company.Id, ChangedBy = "TaskFlow", Change = $"Billing: Trial started on {Plan.Name}; it ends {company.TrialEndsOn:dd MMM yyyy}" });
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            await DueDateReminderService.NotifyOwnerAsync(email, _config, company, $"Signed up ({user.FullName}, {Input.Email}); trial of {Plan.Name} until {company.TrialEndsOn:dd MMM yyyy}");
            // Straight in; as a company admin they're asked to set up two-factor sign-in first.
            await _signInManager.SignInAsync(user, isPersistent: false);
            TempData["success"] = $"Welcome to TaskFlow! Your {Company.TrialDays}-day free trial has started.";
            return Redirect("~/");
        }
    }
}
