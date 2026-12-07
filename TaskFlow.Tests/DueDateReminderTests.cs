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

    // Monday from 8:00 company time, once a week: each person gets their own tasks; admins also get the team overview;
    // people who turned email copies off, and people with nothing open (unless admin), get nothing.
    [Fact]
    public async Task WeeklySummary_MondayMorningOnce_OwnTasks_AndTeamOverviewForAdmins()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var company = new Company { Name = "Acme", TimeZoneId = "UTC" };
        db.Companies.Add(company);
        db.SaveChanges();

        Employee Person(string name, bool emailOn = true)
        {
            var user = new ApplicationUser { UserName = name + "@x", Email = name + "@x", CompanyId = company.Id, IsActive = true };
            db.Users.Add(user);
            var e = new Employee { CompanyId = company.Id, FirstName = name, LastName = "X", Email = name + "@x", EmailNotifications = emailOn, ApplicationUserId = user.Id };
            db.Employees.Add(e);
            db.SaveChanges();
            return e;
        }
        var worker = Person("worker"); var admin = Person("admin"); var quiet = Person("quiet", emailOn: false); var idle = Person("idle");
        var role = new Microsoft.AspNetCore.Identity.IdentityRole(TaskFlow.Constants.Roles.CompanyAdmin) { NormalizedName = "COMPANYADMIN" };
        db.Roles.Add(role);
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = admin.ApplicationUserId!, RoleId = role.Id });
        var status = new EmployeeTaskStatus { CompanyId = company.Id, Name = "Pending", IsActive = true };
        var priority = new EmployeeTaskPriority { CompanyId = company.Id, Name = "Normal" };
        db.AddRange(status, priority);
        db.SaveChanges();
        var monday = new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc);
        void Task(Employee who, string title, DateTime due) => db.EmployeeTasks.Add(new EmployeeTask
        {
            CompanyId = company.Id, Title = title, Description = "", DueDate = due, CreatedDate = monday,
            CreatedByEmployeeId = admin.Id, AssignedToEmployeeId = who.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id
        });
        Task(worker, "Late report", monday.Date.AddDays(-2));
        Task(worker, "Friday demo", monday.Date.AddDays(4));
        Task(quiet, "Quiet task", monday.Date);
        db.SaveChanges();

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Host"] = "smtp.x" }).Build();
        var email = new Mock<IEmailSender>();

        Assert.Equal(0, await DueDateReminderService.SendWeeklySummariesAsync(db, email.Object, config, monday.AddHours(-2)));   // 7:00: too early
        Assert.Equal(2, await DueDateReminderService.SendWeeklySummariesAsync(db, email.Object, config, monday));               // worker + admin
        Assert.Equal(0, await DueDateReminderService.SendWeeklySummariesAsync(db, email.Object, config, monday.AddHours(3)));   // once a week

        email.Verify(e => e.SendEmailAsync("worker@x", "Your week in Acme",
            It.Is<string>(b => b.Contains("Overdue") && b.Contains("Late report") && b.Contains("Due this week") && b.Contains("Friday demo") && !b.Contains("Team overview"))), Times.Once);
        email.Verify(e => e.SendEmailAsync("admin@x", It.IsAny<string>(), It.Is<string>(b => b.Contains("Team overview") && b.Contains("worker X"))), Times.Once);
        email.Verify(e => e.SendEmailAsync("quiet@x", It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        email.Verify(e => e.SendEmailAsync("idle@x", It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }
}
