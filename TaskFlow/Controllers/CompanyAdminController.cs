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
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly string _storageRoot;
        private const int MaxLogoBytes = 512 * 1024;

        public CompanyAdminController(AppDbContext context, ICurrentUserServices currentUser, UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager, IWebHostEnvironment env, Microsoft.Extensions.Options.IOptions<TaskFlow.ViewModels.Settings.AttachmentSettings> settings) : base(currentUser, context)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _storageRoot = Path.Combine(env.ContentRootPath, settings.Value.StorageRoot);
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
        // Our own plan, payments, receipts and billing timeline. A Khalti payment left unconfirmed (tab closed before coming
        // back) is checked here first, so it shows as soon as Khalti has it.
        public async Task<IActionResult> Billing([FromServices] TaskFlow.Services.KhaltiClient khalti, [FromServices] TaskFlow.Services.EsewaClient esewa)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            if (company.PendingKhaltiPidx is string pidx && khalti.IsConfigured
                && await khalti.ConfirmAsync(_db, company, pidx, FullName ?? UserEmail ?? "") is string message)
                await ShowPaymentResultAsync(company, message);
            if (company.PendingEsewaId is string esewaId && esewa.IsConfigured
                && await esewa.ConfirmAsync(_db, company, esewaId, FullName ?? UserEmail ?? "") is string esewaMessage)
                await ShowPaymentResultAsync(company, esewaMessage);
            ViewBag.Plans = await _db.SubscriptionPlans.Where(p => p.IsActive || p.Id == company.PlanId).OrderBy(p => p.PriceMonthly).ToListAsync();
            ViewBag.KhaltiReady = khalti.IsConfigured;
            ViewBag.EsewaReady = esewa.IsConfigured;
            return await BillingPageAsync(CompanyId, canManage: false);
        }

        // Shows how an online payment went. When it's paid, the payer's own login is refreshed so the banner and read-only mode
        // lift at once (everyone else's within a minute), and the TaskFlow owner is told.
        private async Task ShowPaymentResultAsync(Company company, string message)
        {
            bool paid = message.StartsWith(TaskFlow.Services.PaymentRecorder.Paid);
            TempData[paid ? "success" : "info"] = message;
            if (!paid)
                return;
            if (await _userManager.GetUserAsync(User) is { } me)
                await _signInManager.RefreshSignInAsync(me);
            await NotifyOwnerAsync(company, message);
        }

        private Task NotifyOwnerAsync(Company company, string what) => TaskFlow.Services.DueDateReminderService.NotifyOwnerAsync(
            HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(),
            HttpContext.RequestServices.GetRequiredService<IConfiguration>(), company, what);

        // Pay the plan's price for one period with Khalti: start the payment and send the person to Khalti's page.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayWithKhalti([FromServices] TaskFlow.Services.KhaltiClient khalti)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            var price = await TaskFlow.Services.PaymentRecorder.AmountDueAsync(_db, company);
            long paisa = (long)Math.Round(price * 100);
            string? error = !khalti.IsConfigured ? "Paying with Khalti isn't set up yet."
                : company.Plan == null ? "Your company has no plan to pay for."
                : company.Plan.Currency != "NPR" ? "Khalti takes Nepali rupees only; your plan is priced in another currency."
                : paisa < TaskFlow.Services.KhaltiClient.MinimumPaisa ? "Khalti needs at least Rs 10."
                : null;
            string? paymentUrl = null;
            if (error == null)
            {
                // Back to this same address (the company's own one), so the person is still signed in when Khalti returns them.
                var site = $"{Request.Scheme}://{Request.Host}";
                (paymentUrl, var pidx, error) = await khalti.InitiateAsync(paisa, $"TF-{company.Id}-{DateTime.UtcNow:yyyyMMddHHmmss}",
                    $"TaskFlow {company.Plan!.Name} ({company.BillingCycle.ToString().ToLower()})", site + Url.Action(nameof(KhaltiReturn)), site, FullName, UserEmail);
                if (error == null)
                {
                    company.PendingKhaltiPidx = pidx;
                    _db.AllowWhileReadOnly = true;   // a company whose subscription ran out must still be able to pay
                    await _db.SaveChangesAsync();
                }
            }
            if (error != null)
            {
                ErrorMessage(error);
                return RedirectToAction(nameof(Billing));
            }
            return Redirect(paymentUrl!);
        }

        // Pay the plan's price for one period with eSewa: a signed form, posted by the browser to eSewa (a page that sends itself).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PayWithEsewa([FromServices] TaskFlow.Services.EsewaClient esewa)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            var price = await TaskFlow.Services.PaymentRecorder.AmountDueAsync(_db, company);
            string? error = !esewa.IsConfigured ? "Paying with eSewa isn't set up yet."
                : company.Plan == null ? "Your company has no plan to pay for."
                : company.Plan.Currency != "NPR" ? "eSewa takes Nepali rupees only; your plan is priced in another currency."
                : price <= 0 ? "Your plan has no price to pay."
                : null;
            if (error != null)
            {
                ErrorMessage(error);
                return RedirectToAction(nameof(Billing));
            }
            var transactionId = TaskFlow.Services.EsewaClient.NewTransactionId(company.Id, price);
            company.PendingEsewaId = transactionId;
            _db.AllowWhileReadOnly = true;   // a company whose subscription ran out must still be able to pay
            await _db.SaveChangesAsync();
            // Back to this same address (the company's own one), so the person is still signed in when eSewa returns them.
            var back = $"{Request.Scheme}://{Request.Host}{Url.Action(nameof(EsewaReturn))}";
            ViewBag.FormUrl = esewa.FormUrl;
            return View(esewa.FormFields(transactionId, back + "?result=success", back + "?result=failure"));
        }

        // eSewa sends the person back here (paid or not). Nothing in the address is trusted: the payment is confirmed with
        // eSewa's status check (EsewaClient.ConfirmAsync), and only our own pending payment counts.
        [HttpGet]
        public async Task<IActionResult> EsewaReturn([FromServices] TaskFlow.Services.EsewaClient esewa)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            if (company.PendingEsewaId is string id && await esewa.ConfirmAsync(_db, company, id, FullName ?? UserEmail ?? "") is string message)
                await ShowPaymentResultAsync(company, message);
            return RedirectToAction(nameof(Billing));
        }

        // Khalti sends the person back here. What it puts in the address isn't trusted: the payment is confirmed with
        // Khalti's lookup (KhaltiClient.ConfirmAsync), and only our own pending payment counts.
        [HttpGet]
        public async Task<IActionResult> KhaltiReturn(string? pidx, [FromServices] TaskFlow.Services.KhaltiClient khalti)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            var message = pidx == null ? null : await khalti.ConfirmAsync(_db, company, pidx, FullName ?? UserEmail ?? "");
            if (message != null)
                await ShowPaymentResultAsync(company, message);
            return RedirectToAction(nameof(Billing));
        }

        // The company filter only finds our own payments.
        public async Task<IActionResult> Receipt(int id)
        {
            var payment = await _db.Payments.Include(p => p.Company).FirstOrDefaultAsync(p => p.Id == id);
            return payment == null ? NotFound() : View("~/Views/Shared/Receipt.cshtml", payment);
        }

        // Billing → Change plan. Limits change at once; the new price applies from the next payment, so open invoices (at the
        // old price) are cancelled. Allowed while read-only: a smaller plan may be what lets the company pay again.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePlan(int planId, TaskFlow.Helpers.BillingCycle billingCycle)
        {
            var company = await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId);
            var plan = await _db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == planId);
            if (plan == null || !Enum.IsDefined(billingCycle))
                return NotFound();
            if (plan.Id == company.PlanId && billingCycle == company.BillingCycle)
            {
                TempData["info"] = $"You're already on {plan.Name}, billed {billingCycle.ToString().ToLower()}.";
                return RedirectToAction(nameof(Billing));
            }
            int people = await _db.Users.CountAsync(u => u.CompanyId == CompanyId && u.IsActive);
            int projects = await _db.Projects.CountAsync(p => p.CompanyId == CompanyId && !p.IsDeleted);
            if (company.PlanChangeRefusal(plan, people, projects) is string error)
            {
                ErrorMessage(error);
                return RedirectToAction(nameof(Billing));
            }

            var from = $"{company.Plan!.Name} ({company.BillingCycle.ToString().ToLower()})";
            (company.PlanId, company.Plan, company.BillingCycle) = (plan.Id, plan, billingCycle);
            foreach (var invoice in await _db.Invoices.Where(i => i.Status == TaskFlow.Models.Invoice.Open).ToListAsync())
            {
                invoice.Status = TaskFlow.Models.Invoice.Cancelled;
                Audit(CompanyId, null, $"{BillingPrefix}Invoice {invoice.Number} cancelled (plan changed)");
            }
            Audit(CompanyId, null, $"{BillingPrefix}Plan changed from {from} to {plan.Name} ({billingCycle.ToString().ToLower()}) by the company; the new price applies from the next payment");
            _db.AllowWhileReadOnly = true;
            await _db.SaveChangesAsync();
            await NotifyOwnerAsync(company, $"Changed plan from {from} to {plan.Name} ({billingCycle.ToString().ToLower()})");
            SuccessMessage($"You're now on {plan.Name}. Its limits apply now; you pay {plan.Currency} {company.Price:#,0.##} per {(billingCycle == TaskFlow.Helpers.BillingCycle.Yearly ? "year" : "month")} from your next payment.");
            return RedirectToAction(nameof(Billing));
        }

        // Company Settings → Download all data: a ZIP of CSVs and attachments (CompanyService.WriteExportAsync), built in a temp
        // file that is deleted when the download ends. Works while read-only (a company that leaves needs it); audited.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExportData()
        {
            var zip = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
            try
            {
                await TaskFlow.Services.CompanyService.WriteExportAsync(_db, CompanyId, _storageRoot, zip);
            }
            catch
            {
                zip.Dispose();
                throw;
            }
            zip.Position = 0;
            Audit(CompanyId, null, "Downloaded all company data");
            _db.AllowWhileReadOnly = true;
            await _db.SaveChangesAsync();
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);
            await NotifyOwnerAsync(company, "Downloaded all its data");
            var safeName = new string(company.Name.Select(ch => char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : '-').ToArray()).Trim('-');
            return File(zip, "application/zip", $"taskflow-{safeName}-{DateTime.UtcNow:yyyy-MM-dd}.zip");
        }

        // Company Settings → Custom task fields: add one (name, type, choices). Values are kept per task by the field's Id.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddTaskField(string name, string type, string? options)
        {
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);
            var fields = TaskField.Parse(company.TaskFields);
            name = (name ?? "").Trim();
            var field = new TaskField(fields.Select(f => f.Id).DefaultIfEmpty(0).Max() + 1, name, type, type == "Choice" ? options?.Trim() : null);
            string? error = name.Length is 0 or > 40 ? "Give the field a name of up to 40 characters."
                : fields.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? $"There's already a field called {name}."
                : !TaskField.Types.Contains(type) ? "Pick a type."
                : type == "Choice" && field.OptionList.Length < 2 ? "Type at least two choices, separated by commas."
                : (options?.Length ?? 0) > 500 ? "The choices can be at most 500 characters in all."
                : fields.Count >= TaskField.Max ? $"You can have up to {TaskField.Max} fields."
                : null;
            if (error != null)
                ErrorMessage(error);
            else
            {
                fields.Add(field);
                company.TaskFields = System.Text.Json.JsonSerializer.Serialize(fields);
                Audit(CompanyId, null, $"Added the task field {name} ({type})");
                await _db.SaveChangesAsync();
                SuccessMessage($"Added {name}. It's on the task form now.");
            }
            return Redirect(Url.Action(nameof(Settings)) + "#task-fields");
        }

        // Removes a field and its values from every task (so a new field can never show an old field's values).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveTaskField(int id)
        {
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);
            var fields = TaskField.Parse(company.TaskFields);
            var field = fields.FirstOrDefault(f => f.Id == id);
            if (field != null)
            {
                fields.Remove(field);
                company.TaskFields = fields.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(fields);
                var key = $"\"{id}\":";
                foreach (var task in await _db.EmployeeTasks.Where(t => t.FieldValues != null && t.FieldValues.Contains(key)).ToListAsync())
                {
                    var values = TaskField.ParseValues(task.FieldValues);
                    values.Remove(id.ToString());
                    task.FieldValues = values.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(values);
                }
                Audit(CompanyId, null, $"Removed the task field {field.Name}");
                await _db.SaveChangesAsync();
                SuccessMessage($"Removed {field.Name}.");
            }
            return Redirect(Url.Action(nameof(Settings)) + "#task-fields");
        }

        // Same: only our own invoices.
        public async Task<IActionResult> Invoice(int id)
        {
            var invoice = await _db.Invoices.Include(i => i.Company).Include(i => i.Payment).FirstOrDefaultAsync(i => i.Id == id);
            return invoice == null ? NotFound() : View("~/Views/Shared/Invoice.cshtml", invoice);
        }

        // Hides the "Getting started" checklist on the dashboard for this company.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> HideGettingStarted()
        {
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);
            company.OnboardingDismissed = true;
            await _db.SaveChangesAsync();
            return RedirectToAction("Index", "Dashboard");
        }

        public async Task<IActionResult> Settings()
        {
            // Plan usage for the header ("3 of 5 people").
            ViewBag.People = await _db.Users.CountAsync(u => u.CompanyId == CompanyId && u.IsActive);
            ViewBag.ProjectCount = await _db.Projects.CountAsync(p => !p.IsDeleted);
            return View(await _db.Companies.Include(c => c.Plan).SingleAsync(c => c.Id == CompanyId));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Settings(Company input, List<DayOfWeek> weekendDays, string? timeZoneId, IFormFile? logo, bool removeLogo)
        {
            var company = await _db.Companies.SingleAsync(c => c.Id == CompanyId);

            byte[]? logoBytes = null;
            if (logo is { Length: > 0 and <= MaxLogoBytes })
            {
                using var ms = new MemoryStream();
                await logo.CopyToAsync(ms);
                logoBytes = ms.ToArray();
            }
            var logoExtension = logoBytes == null ? null : TaskFlow.Helpers.FileHelper.ImageExtension(logoBytes);

            string? error = string.IsNullOrWhiteSpace(input.Name) ? "Company name is required."
                : await _db.Companies.AnyAsync(c => c.Name == input.Name && c.Id != CompanyId) ? "A company with this name already exists."
                : input.TaxNumber?.Trim().Length > 20 ? "The PAN/VAT number is at most 20 characters."
                : logo is { Length: > MaxLogoBytes } ? "The logo must be 512 KB or smaller."
                : logoBytes != null && logoExtension == null ? "The logo must be a PNG, JPEG or WebP image."
                : null;
            if (error != null)
            {
                ModelState.AddModelError("", error);
                return View(company);
            }

            company.Name = input.Name;
            company.Email = input.Email;
            company.PhoneNumber = input.PhoneNumber;
            company.TaxNumber = string.IsNullOrWhiteSpace(input.TaxNumber) ? null : input.TaxNumber.Trim();
            company.Address = input.Address;
            company.WeekendDays = string.Join(",", weekendDays.Distinct()); // DayOfWeek binding rejects unknown values
            if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId ?? string.Empty, out _))
                company.TimeZoneId = timeZoneId!; // only zones this server knows; applies to logins within a minute
            var oldLogo = company.LogoFile;
            if (logoBytes != null)
            {
                var folder = Company.LogoFolder(_storageRoot, CompanyId);
                Directory.CreateDirectory(folder);
                company.LogoFile = $"logo-{Guid.NewGuid():N}{logoExtension}";
                await System.IO.File.WriteAllBytesAsync(Path.Combine(folder, company.LogoFile), logoBytes);
            }
            else if (removeLogo)
                company.LogoFile = null;

            Audit(CompanyId, null, company.LogoFile != oldLogo ? "Changed the company settings and logo" : "Changed the company settings");
            await _db.SaveChangesAsync();
            if (company.LogoFile != oldLogo)
            {
                if (oldLogo != null)
                    TaskFlow.Helpers.FileHelper.DeleteFile(Path.Combine(Company.LogoFolder(_storageRoot, CompanyId), oldLogo));
                // Own sidebar now; everyone else's within a minute (security stamp check).
                if (await _userManager.GetUserAsync(User) is { } me)
                    await _signInManager.RefreshSignInAsync(me);
            }
            SuccessMessage("Company details saved.");
            return RedirectToAction(nameof(Settings));
        }
    }
}
