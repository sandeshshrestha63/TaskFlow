using System.Net;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.DTOs.Notification;
using TaskFlow.Interfaces;
using TaskFlow.Helpers;
using TaskFlow.Models;

namespace TaskFlow.Services.Notifications
{
    public class NotificationService : INotificationService
    {
        private readonly AppDbContext _context;
        private readonly IDateTimeService _dateTimeService;
        private readonly IEmailSender _emailSender;
        private readonly IConfiguration _configuration;
        private readonly ILogger<NotificationService> _logger;
        private readonly IHubContext<LiveHub>? _hub;

        public NotificationService(AppDbContext context, IDateTimeService dateTimeService,
            IEmailSender emailSender, IConfiguration configuration, ILogger<NotificationService> logger,
            IHubContext<LiveHub>? hub = null)
        {
            _context = context;
            _dateTimeService = dateTimeService;
            _emailSender = emailSender;
            _configuration = configuration;
            _logger = logger;
            _hub = hub;
        }

        // Emails a copy of a notification when email is configured and Email:SendNotifications is on.
        // Runs in the background and only logs failures: the in-app notification is already saved
        // and a mail problem must never fail the user's action.
        private async Task EmailCopyAsync(NotificationRequest request, List<int> employeeIds)
        {
            if (!SmtpEmailSender.IsConfigured(_configuration) || !_configuration.GetValue("Email:SendNotifications", true))
                return;

            var addresses = await _context.Employees
                .Where(e => employeeIds.Contains(e.Id) && e.EmailNotifications && e.Email != null && e.Email != "")
                .Select(e => e.Email)
                .ToListAsync();

            string body = $"<p><strong>{WebUtility.HtmlEncode(request.Title)}</strong></p><p>{WebUtility.HtmlEncode(request.Message)}</p>";
            if (await LinkAsync(request) is string link)
                body += $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Open in TaskFlow</a></p>";
            var sender = _emailSender;
            var logger = _logger;
            _ = Task.Run(async () =>
            {
                foreach (var address in addresses)
                {
                    try { await sender.SendEmailAsync(address, request.Title, body); }
                    catch (Exception ex) { logger.LogWarning(ex, "Notification email to {Address} failed", address); }
                }
            });
        }

        // The page the notification is about, on the company's own address when it has one. Needs App:PublicUrl
        // (e.g. https://tasks.example.com): reminders run without a web request, so the site's address must be configured.
        private async Task<string?> LinkAsync(NotificationRequest request)
        {
            var path = request.ReferenceType switch
            {
                ReferenceType.Task => $"/EmployeeTask/Details/{request.ReferenceId}",
                ReferenceType.Project => $"/Project/Details/{request.ReferenceId}",
                _ => null
            };
            if (path == null || request.ReferenceId == null || !Uri.TryCreate(_configuration["App:PublicUrl"], UriKind.Absolute, out var site))
                return null;
            var company = new Company { Subdomain = await _context.Companies.Where(c => c.Id == request.CompanyId).Select(c => c.Subdomain).FirstOrDefaultAsync() };
            var origin = company.WebAddress(site.Scheme, _configuration["App:BaseDomain"] ?? "localhost", site.IsDefaultPort ? null : site.Port)
                ?? site.GetLeftPart(UriPartial.Authority);
            return origin + path;
        }

        public async Task<int> CreateNotificationAsync(
           NotificationRequest request,
           IEnumerable<int> employeeIds)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));

            if (request.CompanyId <= 0)
                throw new ArgumentException("A valid CompanyId is required.", nameof(request.CompanyId));

            if (string.IsNullOrWhiteSpace(request.Title))
                throw new ArgumentException("Notification title is required.", nameof(request.Title));

            if (string.IsNullOrWhiteSpace(request.Message))
                throw new ArgumentException("Notification message is required.", nameof(request.Message));

            if (employeeIds == null)
                return 0;

            var recipientIds = employeeIds
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (!recipientIds.Any())
                return 0;

            var createdDate = _dateTimeService.UtcNow;

            var notifications = recipientIds
                .Select(employeeId => CreateNotification(request, employeeId, createdDate))
                .ToList();

            await _context.Notifications.AddRangeAsync(notifications);

            int saved = await _context.SaveChangesAsync();
            await EmailCopyAsync(request, recipientIds);

            // Recipients with the app open refresh their bell count right away.
            if (_hub != null)
                await _hub.Clients.Groups(recipientIds.Select(LiveHub.EmployeeGroup).ToList()).SendAsync("notification");

            return saved;
        }

        public async Task<int> GetUnreadCountAsync(int employeeId)
        {
            if (employeeId <= 0)
                return 0; // no employee record (e.g. SuperAdmin): no notifications

            return await _context.Notifications
                .Where(n => n.EmployeeId == employeeId
                         && !n.IsDeleted
                         && !n.IsRead)
                .CountAsync();
        }
        public async Task<NotificationResponse?> OpenNotificationAsync(long notificationId, int employeeId)
        {
            if (notificationId <= 0)
                throw new ArgumentException("A valid NotificationId is required.", nameof(notificationId));

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(x =>
                    x.NotificationId == notificationId &&
                    x.EmployeeId == employeeId && // only your own notifications
                    !x.IsDeleted);

            if (notification == null)
                return null;

            if (!notification.IsRead)
            {
                notification.IsRead = true;
                notification.ReadDate = _dateTimeService.UtcNow;

                await _context.SaveChangesAsync();
            }

            return new NotificationResponse
            {
                NotificationId = notification.NotificationId,
                Title = notification.Title,
                Message = notification.Message,
                NotificationType = notification.NotificationType,
                ReferenceType = notification.ReferenceType,
                ReferenceId = notification.ReferenceId,
                Priority = notification.Priority,
                IsRead = notification.IsRead,
                CreatedDate = notification.CreatedDate
            };
        }
        public async Task<List<NotificationResponse>> GetRecentNotificationsAsync(int employeeId, int take = 10)
        {
            if (employeeId <= 0)
                return new();

            if (take <= 0)
                take = 10;

            return await _context.Notifications
                .AsNoTracking()
                .Where(n => n.EmployeeId == employeeId && !n.IsDeleted)
                .OrderByDescending(n => n.CreatedDate)
                .Take(take)
                .Select(n => new NotificationResponse
                {
                    NotificationId = n.NotificationId,
                    Title = n.Title,
                    Message = n.Message,
                    NotificationType = n.NotificationType,
                    ReferenceType = n.ReferenceType,
                    ReferenceId = n.ReferenceId,
                    Priority = n.Priority,
                    IsRead = n.IsRead,
                    CreatedDate = n.CreatedDate
                })
                .ToListAsync();
        }
        public async Task<List<NotificationResponse>> GetNotificationsAsync(int employeeId)
        {
            if (employeeId <= 0)
                return new();

            return await _context.Notifications
                .AsNoTracking()
                .Where(n => n.EmployeeId == employeeId && !n.IsDeleted)
                .OrderByDescending(n => n.CreatedDate)
                // shortcut: shows only the latest 100; add paging if people need older notifications.
                .Take(100)
                .Select(n => new NotificationResponse
                {
                    NotificationId = n.NotificationId,
                    Title = n.Title,
                    Message = n.Message,
                    NotificationType = n.NotificationType,
                    ReferenceType = n.ReferenceType,
                    ReferenceId = n.ReferenceId,
                    Priority = n.Priority,
                    IsRead = n.IsRead,
                    CreatedDate = n.CreatedDate
                })
                .ToListAsync();
        }

        public async Task<bool> MarkAsReadAsync(long notificationId, int employeeId)
        {
            if (notificationId <= 0)
                throw new ArgumentException("A valid NotificationId is required.", nameof(notificationId));

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n => n.NotificationId == notificationId && n.EmployeeId == employeeId && !n.IsDeleted); // only your own

            if (notification == null)
                return false;

            if (notification.IsRead)
                return true;

            notification.IsRead = true;
            notification.ReadDate = _dateTimeService.UtcNow;

            await _context.SaveChangesAsync();

            return true;
        }

        public async Task<bool> MarkAllAsReadAsync(int employeeId)
        {
            if (employeeId <= 0)
                return false;

            var notifications = await _context.Notifications.Where(n => n.EmployeeId == employeeId && !n.IsDeleted && !n.IsRead).ToListAsync();

            if (!notifications.Any())
                return false;

            var readDate = _dateTimeService.UtcNow;

            foreach (var notification in notifications)
            {
                notification.IsRead = true;
                notification.ReadDate = readDate;
            }

            await _context.SaveChangesAsync();

            return true;
        }

        private Notification CreateNotification(
            NotificationRequest request,
            int employeeId,
            DateTime createdDate)
        {
            return new Notification
            {
                CompanyId = request.CompanyId,
                EmployeeId = employeeId,

                Title = request.Title,
                Message = request.Message,

                NotificationType = request.NotificationType,
                ReferenceType = request.ReferenceType,
                ReferenceId = request.ReferenceId,

                Priority = request.Priority,

                IsRead = false,

                CreatedBy = request.CreatedBy,
                CreatedDate = createdDate,

                IsDeleted = false
            };
        }
    }
}