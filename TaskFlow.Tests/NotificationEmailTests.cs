using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TaskFlow.Data;
using TaskFlow.DTOs.Notification;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services.Notifications;
using Xunit;

public class NotificationEmailTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly int _companyId, _employeeId;

    public NotificationEmailTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        var company = new Company { Name = "A" };
        _db.Companies.Add(company);
        _db.SaveChanges();
        var emp = new Employee { CompanyId = company.Id, FirstName = "a", LastName = "a", Email = "worker@example.com" };
        _db.Employees.Add(emp);
        _db.SaveChanges();
        (_companyId, _employeeId) = (company.Id, emp.Id);
    }

    private (NotificationService, Mock<IEmailSender>) Service(bool sendNotifications, bool senderFails = false, string? publicUrl = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Host"] = "smtp.example.com",
            ["Email:SendNotifications"] = sendNotifications.ToString(),
            ["App:PublicUrl"] = publicUrl,
            ["App:BaseDomain"] = "tasks.example.com"
        }).Build();
        var sender = new Mock<IEmailSender>();
        if (senderFails)
            sender.Setup(s => s.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                  .ThrowsAsync(new InvalidOperationException("SMTP down"));
        var service = new NotificationService(_db, Mock.Of<IDateTimeService>(d => d.UtcNow == DateTime.UtcNow),
            sender.Object, config, NullLogger<NotificationService>.Instance);
        return (service, sender);
    }

    private NotificationRequest Request() => new() { CompanyId = _companyId, Title = "Task assigned", Message = "You have a new task" };

    // The email is sent in the background; give it a moment.
    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int i = 0; i < 50 && !condition(); i++) await Task.Delay(20);
    }

    [Fact]
    public async Task SendsEmailCopyToRecipient()
    {
        var (service, sender) = Service(sendNotifications: true);
        await service.CreateNotificationAsync(Request(), new[] { _employeeId });

        await WaitForAsync(() => sender.Invocations.Count > 0);
        sender.Verify(s => s.SendEmailAsync("worker@example.com", "Task assigned", It.Is<string>(b => b.Contains("You have a new task"))), Times.Once);
    }

    // The email links to the task on the company's own address (lumbini.tasks.example.com), not the main one.
    [Fact]
    public async Task EmailLinksToTheTaskOnTheCompanysAddress()
    {
        _db.Companies.Single(c => c.Id == _companyId).Subdomain = "lumbini";
        _db.SaveChanges();
        var (service, sender) = Service(sendNotifications: true, publicUrl: "https://tasks.example.com");
        var request = Request();
        (request.ReferenceType, request.ReferenceId) = (TaskFlow.Helpers.ReferenceType.Task, 42);
        await service.CreateNotificationAsync(request, new[] { _employeeId });

        await WaitForAsync(() => sender.Invocations.Count > 0);
        sender.Verify(s => s.SendEmailAsync("worker@example.com", "Task assigned",
            It.Is<string>(b => b.Contains("href=\"https://lumbini.tasks.example.com/EmployeeTask/Details/42\""))), Times.Once);
    }

    [Fact]
    public async Task NoEmailWhenSendNotificationsIsOff()
    {
        var (service, sender) = Service(sendNotifications: false);
        await service.CreateNotificationAsync(Request(), new[] { _employeeId });

        await Task.Delay(200);
        sender.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task NoEmailForEmployeeWhoTurnedItOff()
    {
        _db.Employees.Single(e => e.Id == _employeeId).EmailNotifications = false;
        _db.SaveChanges();
        var (service, sender) = Service(sendNotifications: true);
        await service.CreateNotificationAsync(Request(), new[] { _employeeId });

        await Task.Delay(200);
        sender.VerifyNoOtherCalls();
        Assert.Equal(1, _db.Notifications.Count()); // in-app notification still created
    }

    [Fact]
    public async Task MailFailureDoesNotFailTheNotification()
    {
        var (service, sender) = Service(sendNotifications: true, senderFails: true);
        int saved = await service.CreateNotificationAsync(Request(), new[] { _employeeId });

        await WaitForAsync(() => sender.Invocations.Count > 0);
        Assert.Equal(1, saved);
        Assert.Equal(1, _db.Notifications.Count());
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
