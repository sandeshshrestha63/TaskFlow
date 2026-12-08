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
                    FirstName = user.FullName,   // whole name: splitting it lost middle names
                    Email = user.Email,
                    CompanyName = user.Company?.Name,
                    Role = roles.FirstOrDefault(),
                    IsActive = user.IsActive,
                    EmailConfirmed = user.EmailConfirmed,
                    CreatedAt = user.CreatedAt
                });
            }
            return View(model);
        }

        // Admin actions and permission changes, newest first. The company filter limits a company admin to their company;
        // the SuperAdmin sees every company.
        [HttpGet]
        // Filters: search = words in the entry (e.g. "password"), by = who did it, person = whose account (email),
        // from/to = dates in the company's time zone. export = true downloads the same filtered list as CSV.
        public async Task<IActionResult> AuditLog(string? search, string? by, string? person, DateTime? from, DateTime? to, bool export = false, int page = 1)
        {
            var zone = CurrentUser.TimeZone; // the company's time zone (UTC for the SuperAdmin)
            var query = from log in _db.PermissionChangeLogs
                        join user in _db.Users on log.TargetUserId equals user.Id into targets
                        from target in targets.DefaultIfEmpty()
                        join company in _db.Companies on log.CompanyId equals company.Id
                        select new { log.CreatedDate, log.ChangedBy, log.Change, Target = target != null ? target.Email : null, Company = company.Name };

            // Filter choices come from the entries themselves (company-filtered for company admins).
            ViewBag.ByChoices = await query.Select(x => x.ChangedBy).Distinct().OrderBy(x => x).ToListAsync();
            ViewBag.PersonChoices = await query.Where(x => x.Target != null).Select(x => x.Target!).Distinct().OrderBy(x => x).ToListAsync();

            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(x => x.Change.Contains(search.Trim()));
            if (!string.IsNullOrWhiteSpace(by))
                query = query.Where(x => x.ChangedBy == by);
            if (!string.IsNullOrWhiteSpace(person))
                query = query.Where(x => x.Target == person);
            if (from.HasValue)
            {
                var fromUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(from.Value.Date, DateTimeKind.Unspecified), zone);
                query = query.Where(x => x.CreatedDate >= fromUtc);
            }
            if (to.HasValue)
            {
                var toUtc = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(to.Value.Date.AddDays(1), DateTimeKind.Unspecified), zone);
                query = query.Where(x => x.CreatedDate < toUtc);
            }
            query = query.OrderByDescending(x => x.CreatedDate);
            DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

            if (export)
            {
                // shortcut: capped at 10,000 rows; add date-range batching if a company ever logs more.
                var all = await query.Take(10_000).ToListAsync();
                var csv = new System.Text.StringBuilder();
                csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row("When", "Company", "By", "What", "Person"));
                foreach (var r in all)
                    csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(Local(r.CreatedDate).ToString("yyyy-MM-dd HH:mm"), r.Company, r.ChangedBy, r.Change, r.Target));
                var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
                return File(bytes, "text/csv", $"audit-log-{DateTime.UtcNow:yyyyMMdd}.csv");
            }

            const int pageSize = 50;
            int total = await query.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);
            ViewBag.Paging = (page, totalPages);
            ViewBag.Total = total;

            var rows = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
            return View(rows.Select(r => (When: Local(r.CreatedDate), By: r.ChangedBy, What: r.Change, Person: r.Target, Company: r.Company)).ToList());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleActive(string id)
        {
            var user = await FindManageableUserAsync(id);
            if (user == null)
                return NotFound();
            // Reactivating counts against the plan too.
            if (!user.IsActive && user.CompanyId is int planCompany && await PlanRefusalAsync(planCompany, person: true) is string full)
            {
                ErrorMessage(full);
                return RedirectToAction(nameof(Index));
            }

            user.IsActive = !user.IsActive;
            if (user.CompanyId is int companyId)
                Audit(companyId, user.Id, $"{(user.IsActive ? "Reactivated" : "Deactivated")} {user.Email}");
            // Saves the user (and the audit entry) and invalidates their login, so a deactivated user is out within a minute.
            await _userManager.UpdateSecurityStampAsync(user);

            SuccessMessage(user.IsActive ? $"{user.Email} activated." : $"{user.Email} deactivated and logged out.");
            return RedirectToAction(nameof(Index));
        }

        // Personal data request: one person's own data as a ZIP (CompanyService.WriteExportAsync for that person). Audited.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportPersonData(string id, [FromServices] IWebHostEnvironment env,
            [FromServices] Microsoft.Extensions.Options.IOptions<TaskFlow.ViewModels.Settings.AttachmentSettings> settings)
        {
            var user = await FindManageableUserAsync(id);
            var employee = user?.CompanyId == null ? null : await _context.Employees.FirstOrDefaultAsync(e => e.ApplicationUserId == user.Id);
            if (user == null || employee == null)
                return NotFound();
            var zip = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
            try
            {
                await TaskFlow.Services.CompanyService.WriteExportAsync(_context, employee.CompanyId, Path.Combine(env.ContentRootPath, settings.Value.StorageRoot), zip, employee.Id);
            }
            catch
            {
                zip.Dispose();
                throw;
            }
            zip.Position = 0;
            Audit(employee.CompanyId, user.Id, $"Downloaded the personal data of {user.FullName ?? user.Email}");
            _context.AllowWhileReadOnly = true;
            await _context.SaveChangesAsync();
            return File(zip, "application/zip", $"taskflow-person-{employee.Id}-{DateTime.UtcNow:yyyy-MM-dd}.zip");
        }

        // Personal data request: remove the name, email and sign-in of someone who has left (must be deactivated first).
        // Their work stays under "Former employee N". Can't be undone.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemovePersonalData(string id)
        {
            var user = await FindManageableUserAsync(id);
            if (user == null)
                return NotFound();
            if (user.IsActive)
            {
                ErrorMessage("Deactivate the person first.");
                return RedirectToAction(nameof(Index));
            }
            var label = await TaskFlow.Services.CompanyService.RemovePersonalDataAsync(_context, user);
            if (user.CompanyId is int companyId)
                Audit(companyId, user.Id, $"Removed the personal data of a former employee; they're now shown as {label}");
            _context.AllowWhileReadOnly = true;
            await _context.SaveChangesAsync();
            SuccessMessage($"Personal data removed. Their work now shows as {label}.");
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
            // The admin reset is also the way back in for someone who lost their phone and recovery codes.
            bool hadTwoFactor = await _userManager.GetTwoFactorEnabledAsync(user);
            if (hadTwoFactor)
            {
                await _userManager.SetTwoFactorEnabledAsync(user, false);
                await _userManager.ResetAuthenticatorKeyAsync(user);
            }
            if (user.CompanyId is int companyId)
            {
                Audit(companyId, user.Id, $"Reset the password of {user.Email}" + (hadTwoFactor ? " (two-factor sign-in turned off)" : ""));
                await _context.SaveChangesAsync();
            }
            SuccessMessage($"Password reset for {user.Email}." + (hadTwoFactor ? " Two-factor sign-in was turned off; they can turn it on again." : "")
                + " Give them the new password and ask them to change it.");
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
        public async Task<IActionResult> Create(UserViewModel model,
            [FromServices] Microsoft.AspNetCore.Identity.UI.Services.IEmailSender emailSender, [FromServices] IConfiguration configuration)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Company admins can only add employees to their own company; never trust these from the form.
            if (IsCompanyAdmin)
            {
                model.CompanyId = CompanyId;
                model.Role = Roles.Employee;
            }
            if (model.CompanyId is int planCompany && await PlanRefusalAsync(planCompany, person: true) is string full)
            {
                ModelState.AddModelError("", full);
                return View(model);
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
            Audit(model.CompanyId.Value, user.Id, $"Added {user.Email} as {(model.Role == Roles.CompanyAdmin ? "company admin" : "employee")}");
            await _context.SaveChangesAsync();

            if (model.Role == Roles.Employee)
            {
                // New employees start with the defaults, limited to what the company can use.
                var companySet = await GetPermissionsAsync(user.CompanyId!.Value, Roles.CompanyAdmin);
                await SavePermissionsAsync(user.CompanyId.Value, Roles.Employee,
                    Permissions.EmployeeDefaults.Intersect(companySet), user.Id);
            }
            // Welcome email with a confirmation link, so a mistyped address shows up as "Not confirmed" (never the password).
            string emailNote = "";
            if (TaskFlow.Services.SmtpEmailSender.IsConfigured(configuration))
            {
                var code = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
                    System.Text.Encoding.UTF8.GetBytes(await _userManager.GenerateEmailConfirmationTokenAsync(user)));
                var link = Company.EmailLink(await _context.Companies.FindAsync(user.CompanyId), Request, configuration["App:BaseDomain"],
                    Url.Page("/Account/ConfirmEmail", null, new { area = "Identity", userId = user.Id, code })!);
                try
                {
                    await emailSender.SendEmailAsync(user.Email!, "Your TaskFlow account",
                        $"An account was created for you on TaskFlow. Your admin will give you your password.<br>" +
                        $"Please <a href=\"{System.Text.Encodings.Web.HtmlEncoder.Default.Encode(link)}\">confirm this is your email</a> (the link works for 2 hours; you can ask for a new one from your profile).");
                    emailNote = " A welcome email with a confirmation link was sent.";
                }
                catch (Exception)
                {
                    emailNote = " The welcome email couldn't be sent; they can confirm their email later from their profile.";
                }
            }
            SuccessMessage($"{model.FirstName} {model.LastName} was added." + emailNote);
            return RedirectToAction("Index", "User");
        }
    }
}
