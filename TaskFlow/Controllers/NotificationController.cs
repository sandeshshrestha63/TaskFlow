using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;

namespace TaskFlow.Controllers
{
    public class NotificationController : BaseController
    {
        private readonly INotificationService _notificationService;
        public NotificationController(ICurrentUserServices currentUser, AppDbContext db, INotificationService notificationService) : base(currentUser,db) { 

            _notificationService = notificationService;
        }

        // GET: /Notification
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var notifications = await _notificationService.GetNotificationsAsync(EmployeeId);

            // Null for users without an employee record (SuperAdmin): the email switch is hidden.
            ViewBag.EmailNotifications = await _db.Employees.Where(e => e.Id == EmployeeId)
                .Select(e => (bool?)e.EmailNotifications).FirstOrDefaultAsync();

            return View(notifications);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleEmail()
        {
            var employee = await _db.Employees.FirstOrDefaultAsync(e => e.Id == EmployeeId);
            if (employee == null)
                return NotFound();

            employee.EmailNotifications = !employee.EmailNotifications;
            await _db.SaveChangesAsync();
            SuccessMessage(employee.EmailNotifications ? "Email notifications turned on." : "Email notifications turned off.");
            return RedirectToAction(nameof(Index));
        }

        // GET: /Notification/GetUnreadCount
        [HttpGet]
        public async Task<IActionResult> GetUnreadCount()
        {
            var unreadCount = await _notificationService.GetUnreadCountAsync(EmployeeId);

            return Json(new
            {
                count = unreadCount
            });
        }

        // GET: /Notification/GetRecentNotifications
        [HttpGet]
        public async Task<IActionResult> GetRecentNotifications()
        {
            var notifications = await _notificationService.GetRecentNotificationsAsync(EmployeeId);

            return PartialView("_NotificationDropdown", notifications);
        }

        [HttpGet]
        public async Task<IActionResult> Open(long id)
        {
            var notification = await _notificationService.OpenNotificationAsync(id, EmployeeId);

            if (notification == null)
            {
                TempData["Error"] = "Notification not found.";
                return RedirectToAction(nameof(Index));
            }

            switch (notification.ReferenceType)
            {
                case ReferenceType.Task:
                    return RedirectToAction(
                        "Details",
                        "EmployeeTask",
                        new { id = notification.ReferenceId });

                case ReferenceType.Project:
                    return RedirectToAction(
                        "Details",
                        "Project",
                        new { id = notification.ReferenceId });

                case ReferenceType.Employee:
                    return RedirectToAction(
                        "Details",
                        "Employee",
                        new { id = notification.ReferenceId });

                case ReferenceType.Department:
                    return RedirectToAction(
                        "Details",
                        "Department",
                        new { id = notification.ReferenceId });

                default:
                    return RedirectToAction(nameof(Index));
            }
        }

        // POST: /Notification/MarkAsRead
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsRead(long id)
        {
            var success = await _notificationService.MarkAsReadAsync(id, EmployeeId);

            return Json(new
            {
                success
            });
        }

        // POST: /Notification/MarkAllAsRead
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAllAsRead()
        {
            var success = await _notificationService.MarkAllAsReadAsync(EmployeeId);

            return Json(new
            {
                success
            });
        }
    }
}
