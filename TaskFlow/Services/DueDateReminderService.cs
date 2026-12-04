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
    }
}
