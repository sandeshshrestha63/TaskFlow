using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.Services.Notifications;
using Xunit;

public class DueDateReminderTests
{
    [Fact]
    public async Task SendsDueTomorrowAndOverdueOnce_SkipsDoneTodayAndInactiveCompanies()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();

        var today = new DateTime(2026, 12, 4);
        var active = new Company { Name = "Active" };
        var inactive = new Company { Name = "Inactive", IsActive = false };
        db.Companies.AddRange(active, inactive);
        db.SaveChanges();

        int NewTask(Company c, string title, DateTime due, bool completed = false)
        {
            var emp = new Employee { CompanyId = c.Id, FirstName = "a", LastName = "a", Email = title + "@x" };
            var status = new EmployeeTaskStatus { CompanyId = c.Id, Name = "s-" + title, ColorCode = "#000", IsActive = true };
            var priority = new EmployeeTaskPriority { CompanyId = c.Id, Name = "p-" + title };
            db.AddRange(emp, status, priority);
            db.SaveChanges();
            var t = new EmployeeTask
            {
                CompanyId = c.Id, Title = title, Description = "", DueDate = due, CreatedDate = today,
                CreatedByEmployeeId = emp.Id, AssignedToEmployeeId = emp.Id,
                EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id,
                CompletedDate = completed ? today : null
            };
            db.EmployeeTasks.Add(t);
            db.SaveChanges();
            return t.Id;
        }

        int dueTomorrow = NewTask(active, "tomorrow", today.AddDays(1));
        int overdue = NewTask(active, "late", today.AddDays(-2));
        NewTask(active, "today", today);
        NewTask(active, "done", today.AddDays(-2), completed: true);
        NewTask(active, "later", today.AddDays(5));
        NewTask(inactive, "inactive", today.AddDays(-1));

        var notifications = new NotificationService(db, Mock.Of<IDateTimeService>(d => d.UtcNow == today),
            Mock.Of<IEmailSender>(), new ConfigurationBuilder().Build(), NullLogger<NotificationService>.Instance);

        // 19:00 UTC on Dec 3 is already Dec 4 in Kathmandu (the companies' default zone): "today" must be Dec 4.
        Assert.Equal(2, await DueDateReminderService.SendRemindersAsync(db, notifications, today.AddHours(-5)));
        Assert.Equal(0, await DueDateReminderService.SendRemindersAsync(db, notifications, today.AddHours(-5))); // already sent

        var sent = db.Notifications.Select(n => new { n.ReferenceId, n.NotificationType }).ToList();
        Assert.Contains(sent, n => n.ReferenceId == dueTomorrow && n.NotificationType == NotificationType.DeadlineReminder);
        Assert.Contains(sent, n => n.ReferenceId == overdue && n.NotificationType == NotificationType.Overdue);
        Assert.Equal(2, sent.Count);
    }
}
