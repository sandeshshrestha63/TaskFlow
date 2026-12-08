using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.DTOs.Notification;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    // Hourly background job: tells assignees when an open task is due tomorrow or is overdue.
    // Goes through INotificationService, so the bell, live update and email copy (if enabled) all apply.
    public class DueDateReminderService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopes;
        private readonly ILogger<DueDateReminderService> _logger;

        public DueDateReminderService(IServiceScopeFactory scopes, ILogger<DueDateReminderService> logger)
        {
            _scopes = scopes;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); // let the app finish starting
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopes.CreateScope();
                    int sent = await SendRemindersAsync(
                        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                        scope.ServiceProvider.GetRequiredService<INotificationService>(),
                        DateTime.UtcNow);
                    if (sent > 0)
                        _logger.LogInformation("Sent {Count} due-date reminders", sent);
                    int summaries = await SendWeeklySummariesAsync(
                        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(),
                        scope.ServiceProvider.GetRequiredService<IConfiguration>(),
                        DateTime.UtcNow, _logger);
                    if (summaries > 0)
                        _logger.LogInformation("Sent {Count} weekly summary emails", summaries);
                    int billing = await SendBillingRemindersAsync(
                        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(),
                        scope.ServiceProvider.GetRequiredService<IConfiguration>(),
                        DateTime.UtcNow, _logger);
                    if (billing > 0)
                        _logger.LogInformation("Sent {Count} billing reminder emails", billing);
                    int invoices = await SendAutoInvoicesAsync(
                        scope.ServiceProvider.GetRequiredService<AppDbContext>(),
                        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(),
                        scope.ServiceProvider.GetRequiredService<IConfiguration>(),
                        DateTime.UtcNow, _logger);
                    if (invoices > 0)
                        _logger.LogInformation("Sent {Count} automatic invoices", invoices);
                    // Online payments started but never confirmed (the person closed the tab before coming back).
                    var khalti = scope.ServiceProvider.GetRequiredService<KhaltiClient>();
                    var esewa = scope.ServiceProvider.GetRequiredService<EsewaClient>();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    foreach (var company in await db.Companies.Include(c => c.Plan)
                                 .Where(c => c.PendingKhaltiPidx != null || c.PendingEsewaId != null).ToListAsync(stoppingToken))
                    {
                        var paid = new List<string?>();
                        if (company.PendingKhaltiPidx is string pidx && khalti.IsConfigured)
                            paid.Add(await khalti.ConfirmAsync(db, company, pidx, "Khalti (automatic check)"));
                        if (company.PendingEsewaId is string esewaId && esewa.IsConfigured)
                            paid.Add(await esewa.ConfirmAsync(db, company, esewaId, "eSewa (automatic check)"));
                        foreach (var message in paid.Where(m => m?.StartsWith(PaymentRecorder.Paid) == true))
                            await NotifyOwnerAsync(scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UI.Services.IEmailSender>(),
                                scope.ServiceProvider.GetRequiredService<IConfiguration>(), company, message!, _logger);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Due-date reminders failed; retrying next hour");
                }
                await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
            }
        }

        // Runs without a logged-in user, so the company filter is off and every active company is covered.
        // Each task gets each kind of reminder once.
        // shortcut: a moved due date doesn't re-trigger a reminder already sent; track the date reminded if that matters.
        public static async Task<int> SendRemindersAsync(AppDbContext db, INotificationService notifications, DateTime utcNow)
        {
            // "Today" is each company's own local date.
            var companyToday = (await db.Companies.Where(c => c.IsActive).Select(c => new { c.Id, c.TimeZoneId }).ToListAsync())
                .ToDictionary(c => c.Id, c => TimeZoneInfo.ConvertTimeFromUtc(utcNow, Company.FindTimeZone(c.TimeZoneId)).Date);

            var latest = utcNow.Date.AddDays(2); // covers "tomorrow" in every time zone; refined per company below
            var tasks = (await db.EmployeeTasks
                .Where(t => !t.IsDeleted && t.CompletedDate == null && t.AssignedToEmployeeId != null
                         && t.DueDate.HasValue && t.DueDate.Value.Date <= latest && t.Company.IsActive)
                .Select(t => new { t.Id, t.Title, t.CompanyId, Assignee = t.AssignedToEmployeeId!.Value, Due = t.DueDate!.Value.Date })
                .ToListAsync())
                .Where(t => companyToday.ContainsKey(t.CompanyId) && t.Due <= companyToday[t.CompanyId].AddDays(1));

            int sent = 0;
            foreach (var t in tasks)
            {
                var today = companyToday[t.CompanyId];
                var type = t.Due < today ? NotificationType.Overdue : NotificationType.DeadlineReminder;
                bool alreadySent = await db.Notifications.AnyAsync(n =>
                    n.ReferenceType == ReferenceType.Task && n.ReferenceId == t.Id && n.NotificationType == type && n.EmployeeId == t.Assignee);
                if (alreadySent || t.Due == today)
                    continue; // due today: the "due tomorrow" reminder already went out yesterday

                await notifications.CreateNotificationAsync(new NotificationRequest
                {
                    CompanyId = t.CompanyId,
                    Title = type == NotificationType.Overdue ? "Task overdue" : "Task due tomorrow",
                    Message = type == NotificationType.Overdue
                        ? $"'{t.Title}' was due on {t.Due:dd MMM yyyy} and isn't completed."
                        : $"'{t.Title}' is due tomorrow ({t.Due:dd MMM yyyy}).",
                    NotificationType = type,
                    ReferenceType = ReferenceType.Task,
                    ReferenceId = t.Id,
                    Priority = type == NotificationType.Overdue ? NotificationPriority.High : NotificationPriority.Normal
                }, new[] { t.Assignee });
                sent++;
            }
            return sent;
        }

        // Creates an invoice for one billing period from the due date, emails it to the company admins (when email is set
        // up) and puts it on the billing timeline. Saves. Used by the SuperAdmin's "Send invoice" and by automatic invoices.
        public static async Task<(Invoice Invoice, int Emailed)> SendInvoiceAsync(AppDbContext db, Microsoft.AspNetCore.Identity.UI.Services.IEmailSender email,
            IConfiguration config, Company company, decimal amount, DateTime dueOn, string? note, string sentBy, ILogger? logger = null)
        {
            var (from, to) = company.NextPeriod(dueOn.Date);
            var invoice = new Invoice
            {
                CompanyId = company.Id, Amount = amount, Currency = company.Plan!.Currency, IssuedOn = company.LocalToday(DateTime.UtcNow),
                DueOn = dueOn.Date, PeriodFrom = from, PeriodTo = to, PlanName = company.Plan.Name, Note = note,
                CreatedBy = sentBy, CreatedDate = DateTime.UtcNow
            };
            db.Invoices.Add(invoice);
            await db.SaveChangesAsync();   // for its number

            int sent = 0;
            if (SmtpEmailSender.IsConfigured(config))
            {
                var link = company.SiteOrigin(config["App:PublicUrl"], config["App:BaseDomain"]) is string origin
                    ? $"<p><a href=\"{System.Net.WebUtility.HtmlEncode($"{origin}/CompanyAdmin/Invoice/{invoice.Id}")}\">See the invoice and pay</a></p>" : "";
                var subject = $"TaskFlow invoice {invoice.Number}: {invoice.Currency} {amount:#,0.##} due {invoice.DueOn:dd MMM yyyy}";
                var body = $"<p>Hello,</p><p>Here is invoice {invoice.Number} for {System.Net.WebUtility.HtmlEncode(company.Name)}: "
                    + $"{invoice.Currency} {amount:#,0.00} for the {System.Net.WebUtility.HtmlEncode(invoice.PlanName)} plan, {from:dd MMM yyyy} – {to:dd MMM yyyy}, "
                    + $"due by {invoice.DueOn:dd MMM yyyy}.</p>"
                    + (note == null ? "" : $"<p>{System.Net.WebUtility.HtmlEncode(note)}</p>")
                    + "<p>Pay by Khalti or eSewa from your Billing page when offered, or by bank transfer or cash and let your TaskFlow contact know.</p>" + link;
                foreach (var address in await CompanyAdminEmailsAsync(db, company.Id))
                {
                    try { await email.SendEmailAsync(address, subject, body); sent++; }
                    catch (Exception ex) { logger?.LogWarning(ex, "Invoice email to {Address} failed", address); }   // the invoice stands; it's on their Billing page
                }
            }
            db.PermissionChangeLogs.Add(new PermissionChangeLog
            {
                CompanyId = company.Id, ChangedBy = sentBy,
                Change = $"Billing: Invoice {invoice.Number} sent: {invoice.Currency} {amount:#,0.##} for {from:dd MMM yyyy} – {to:dd MMM yyyy}, due {invoice.DueOn:dd MMM yyyy}{(sent > 0 ? "; emailed to the company admins" : "")}"
            });
            await db.SaveChangesAsync();
            return (invoice, sent);
        }

        // Billing:AutoInvoiceDays before a trial or paid period ends, invoice the plan's price for the next period. Once per
        // due date: not when an invoice is already open, nor when one for that date exists (paid, or cancelled by the SuperAdmin).
        public static async Task<int> SendAutoInvoicesAsync(AppDbContext db, Microsoft.AspNetCore.Identity.UI.Services.IEmailSender email,
            IConfiguration config, DateTime utcNow, ILogger? logger = null)
        {
            if (!int.TryParse(config["Billing:AutoInvoiceDays"], out var days) || days <= 0)
                return 0;
            int made = 0;
            foreach (var company in await db.Companies.Include(c => c.Plan).Where(c => c.IsActive && c.PlanId != null).ToListAsync())
            {
                var today = company.LocalToday(utcNow);
                var (state, date) = company.Billing(today);
                if (state is not (TaskFlow.Helpers.BillingState.Trial or TaskFlow.Helpers.BillingState.Active) || date!.Value > today.AddDays(days) || company.Price <= 0)
                    continue;
                var due = date.Value.Date;
                if (await db.Invoices.IgnoreQueryFilters().AnyAsync(i => i.CompanyId == company.Id && (i.Status == Invoice.Open || i.DueOn == due)))
                    continue;
                await SendInvoiceAsync(db, email, config, company, company.Price, due, null, "TaskFlow (automatic)", logger);
                made++;
            }
            return made;
        }

        // A note to the TaskFlow owner (Billing:NotifyEmail) about something a company did: paid online, changed plan,
        // downloaded its data. Needs email set up; never fails the caller.
        public static async Task NotifyOwnerAsync(Microsoft.AspNetCore.Identity.UI.Services.IEmailSender email, IConfiguration config,
            Company company, string what, ILogger? logger = null)
        {
            var to = config["Billing:NotifyEmail"];
            if (string.IsNullOrWhiteSpace(to) || !SmtpEmailSender.IsConfigured(config))
                return;
            var link = Uri.TryCreate(config["App:PublicUrl"], UriKind.Absolute, out var site)
                ? $"<p><a href=\"{System.Net.WebUtility.HtmlEncode($"{site.GetLeftPart(UriPartial.Authority)}/Company/Billing/{company.Id}")}\">Open its billing</a></p>" : "";
            try
            {
                await email.SendEmailAsync(to, $"TaskFlow · {company.Name}: {what}",
                    $"<p><strong>{System.Net.WebUtility.HtmlEncode(company.Name)}</strong>: {System.Net.WebUtility.HtmlEncode(what)}</p>" + link);
            }
            catch (Exception ex) { logger?.LogWarning(ex, "Owner notification for company {Id} failed", company.Id); }
        }

        public static Task<List<string>> CompanyAdminEmailsAsync(AppDbContext db, int companyId) => db.Users
            .Where(u => u.CompanyId == companyId && u.IsActive && u.Email != null
                     && db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == TaskFlow.Constants.Roles.CompanyAdmin)))
            .Select(u => u.Email!).ToListAsync();

        // Billing reminders to company admins: 7 days before a trial or paid period ends, and again when it's overdue (grace days).
        // Once per date (Company.LastBillingReminder); each goes on the company's billing timeline. Needs email set up.
        public static async Task<int> SendBillingRemindersAsync(AppDbContext db, Microsoft.AspNetCore.Identity.UI.Services.IEmailSender email,
            IConfiguration config, DateTime utcNow, ILogger? logger = null)
        {
            if (!SmtpEmailSender.IsConfigured(config))
                return 0;
            int sent = 0;
            foreach (var company in await db.Companies.Where(c => c.IsActive && c.PlanId != null).ToListAsync())
            {
                var today = company.LocalToday(utcNow);
                var (state, date) = company.Billing(today);
                bool due = state is TaskFlow.Helpers.BillingState.Trial or TaskFlow.Helpers.BillingState.Active && date!.Value <= today.AddDays(7)
                        || state == TaskFlow.Helpers.BillingState.Overdue;
                if (!due || company.LastBillingReminder == date)
                    continue;

                var subject = state switch
                {
                    TaskFlow.Helpers.BillingState.Trial => $"Your TaskFlow trial ends on {date:dd MMM}",
                    TaskFlow.Helpers.BillingState.Active => $"Your TaskFlow subscription renews on {date:dd MMM}",
                    _ => $"Your TaskFlow payment is overdue: read-only after {date:dd MMM}"
                };
                var body = $"<p>Hello,</p><p>{System.Net.WebUtility.HtmlEncode(subject)} for {System.Net.WebUtility.HtmlEncode(company.Name)}.</p>"
                    + "<p>To keep everything running, pay by bank transfer, eSewa or cash and let your TaskFlow contact know. "
                    + "If it isn't renewed, TaskFlow becomes read-only: your data stays, nothing is deleted, and paying turns it back on.</p>"
                    + (company.SiteOrigin(config["App:PublicUrl"], config["App:BaseDomain"]) is string origin
                        ? $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(origin + "/CompanyAdmin/Billing")}\">See your billing</a></p>" : "");
                foreach (var address in await CompanyAdminEmailsAsync(db, company.Id))
                {
                    try { await email.SendEmailAsync(address, subject, body); sent++; }
                    catch (Exception ex) { logger?.LogWarning(ex, "Billing reminder to {Address} failed", address); }
                }
                company.LastBillingReminder = date;
                db.PermissionChangeLogs.Add(new PermissionChangeLog
                {
                    CompanyId = company.Id, ChangedBy = "TaskFlow", Change = $"Billing: Reminder emailed to the company admins ({subject.Replace("Your TaskFlow ", "")})"
                });
                await db.SaveChangesAsync();
            }
            return sent;
        }

        // Monday from 8:00 company-local time, once per company per week: each person with open tasks gets their overdue,
        // due-this-week and other open tasks by email; company admins also get a team overview. Only people with
        // "Also email me my notifications" on, and only when email is set up (Email:Host and Email:SendNotifications).
        public static async Task<int> SendWeeklySummariesAsync(AppDbContext db, Microsoft.AspNetCore.Identity.UI.Services.IEmailSender email,
            IConfiguration config, DateTime utcNow, ILogger? logger = null)
        {
            if (!SmtpEmailSender.IsConfigured(config) || !config.GetValue("Email:SendNotifications", true))
                return 0;

            int sent = 0;
            foreach (var company in await db.Companies.Where(c => c.IsActive).ToListAsync())
            {
                var local = TimeZoneInfo.ConvertTimeFromUtc(utcNow, Company.FindTimeZone(company.TimeZoneId));
                var today = local.Date;
                if (local.DayOfWeek != DayOfWeek.Monday || local.Hour < 8 || company.LastWeeklySummary == today)
                    continue;
                // Marked first: a mail server failure mustn't resend everyone's summary every hour.
                company.LastWeeklySummary = today;
                await db.SaveChangesAsync();

                var people = await db.Employees
                    .Where(e => e.CompanyId == company.Id && e.EmailNotifications && e.Email != null && e.Email != ""
                             && e.ApplicationUser != null && e.ApplicationUser.IsActive)
                    .Select(e => new { e.Id, e.Email, Name = e.FirstName + " " + e.LastName, e.ApplicationUserId })
                    .ToListAsync();
                var adminUserIds = await db.UserRoles
                    .Where(ur => db.Roles.Any(r => r.Id == ur.RoleId && r.Name == TaskFlow.Constants.Roles.CompanyAdmin))
                    .Select(ur => ur.UserId).ToListAsync();
                var open = await db.EmployeeTasks
                    .Where(t => t.CompanyId == company.Id && !t.IsDeleted && t.CompletedDate == null && t.AssignedToEmployeeId != null)
                    .Select(t => new { t.Id, t.Title, Assignee = t.AssignedToEmployeeId!.Value, Due = t.DueDate })
                    .ToListAsync();
                var weekAgoUtc = utcNow.AddDays(-7);
                int doneLastWeek = await db.EmployeeTasks.CountAsync(t => t.CompanyId == company.Id && !t.IsDeleted && t.CompletedDate >= weekAgoUtc);
                var origin = company.SiteOrigin(config["App:PublicUrl"], config["App:BaseDomain"]);
                string Link(int taskId, string title) => origin == null
                    ? System.Net.WebUtility.HtmlEncode(title)
                    : $"<a href=\"{System.Net.WebUtility.HtmlEncode(origin + "/EmployeeTask/Details/" + taskId)}\">{System.Net.WebUtility.HtmlEncode(title)}</a>";
                string List(string heading, IEnumerable<(int Id, string Title, DateTime? Due)> tasks) =>
                    !tasks.Any() ? "" : $"<p><strong>{heading}</strong></p><ul>" +
                        string.Concat(tasks.Select(t => $"<li>{Link(t.Id, t.Title)}{(t.Due is DateTime d ? $" (due {d:ddd dd MMM})" : "")}</li>")) + "</ul>";

                foreach (var person in people)
                {
                    var mine = open.Where(t => t.Assignee == person.Id).OrderBy(t => t.Due ?? DateTime.MaxValue).Select(t => (t.Id, t.Title, t.Due)).ToList();
                    bool isAdmin = adminUserIds.Contains(person.ApplicationUserId!);
                    if (mine.Count == 0 && !isAdmin)
                        continue;

                    var overdue = mine.Where(t => t.Due?.Date < today).ToList();
                    var thisWeek = mine.Where(t => t.Due?.Date >= today && t.Due?.Date < today.AddDays(7)).ToList();
                    var rest = mine.Except(overdue).Except(thisWeek).ToList();
                    var body = $"<p>Hi {System.Net.WebUtility.HtmlEncode(person.Name)}, here is your week in {System.Net.WebUtility.HtmlEncode(company.Name)}.</p>"
                        + (mine.Count == 0 ? "<p>You have no open tasks.</p>" : $"<p>You have <strong>{mine.Count}</strong> open task(s).</p>")
                        + List("Overdue", overdue) + List("Due this week", thisWeek) + List("Other open tasks", rest);
                    if (isAdmin)
                    {
                        var byPerson = people.Select(p => new
                        {
                            p.Name,
                            Open = open.Count(t => t.Assignee == p.Id),
                            Overdue = open.Count(t => t.Assignee == p.Id && t.Due?.Date < today)
                        }).Where(p => p.Open > 0).OrderByDescending(p => p.Overdue).ThenByDescending(p => p.Open);
                        body += $"<p><strong>Team overview</strong>: {open.Count} open, {open.Count(t => t.Due?.Date < today)} overdue, {doneLastWeek} completed in the last 7 days.</p>"
                            + "<table cellpadding=\"4\"><tr><th align=\"left\">Person</th><th>Open</th><th>Overdue</th></tr>"
                            + string.Concat(byPerson.Select(p => $"<tr><td>{System.Net.WebUtility.HtmlEncode(p.Name)}</td><td align=\"center\">{p.Open}</td><td align=\"center\">{p.Overdue}</td></tr>"))
                            + "</table>";
                    }
                    if (origin != null)
                        body += $"<p><a href=\"{System.Net.WebUtility.HtmlEncode(origin)}\">Open TaskFlow</a></p>";
                    body += "<p style=\"color:#888\">You get this every Monday. To stop, turn off \"Also email me my notifications\" on the Notifications page.</p>";

                    try
                    {
                        await email.SendEmailAsync(person.Email, $"Your week in {company.Name}", body);
                        sent++;
                    }
                    catch (Exception ex)
                    {
                        logger?.LogWarning(ex, "Weekly summary to {Address} failed", person.Email);
                    }
                }
            }
            return sent;
        }
    }
}
