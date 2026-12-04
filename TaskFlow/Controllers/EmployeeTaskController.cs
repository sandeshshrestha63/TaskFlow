using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.Design;
using System.Threading.Tasks;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.ViewModels;
using TaskFlow.ViewModels.EmployeeTask;
using TaskFlow.Exceptions;
using TaskFlow.Services;
using TaskFlow.ViewModels.Requests.Attachments;
using TaskFlow.DTOs.Notification;
using TaskFlow.Helpers;
using TaskFlow.Extensions;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Permissions.TasksView)]
    public class EmployeeTaskController : BaseController
    {
        private ITaskActivityService _activityService;
        private readonly ITaskAttachmentService _taskAttachmentService;
        private readonly INotificationService _notificationService;

        public EmployeeTaskController(ICurrentUserServices currentUser, INotificationService notificationService, ITaskActivityService activityService, ITaskAttachmentService taskAttachmentService, AppDbContext db) : base(currentUser, db)
        {
            _activityService = activityService;
            _taskAttachmentService = taskAttachmentService;
            _notificationService = notificationService;
        }
        // Tasks list filters, shared by the list and the CSV export.
        private async Task<(IQueryable<EmployeeTask> Query, string? Description)> FilterTasksAsync(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter)
        {
            var companyId = CompanyId;

            var query = _db.EmployeeTasks.Include(x => x.AssignedToEmployee)
                            .Include(x => x.EmployeeTaskStatus)
                            .Include(x => x.EmployeeTaskPriority)
                            .Where(x => x.CompanyId == companyId && !x.IsDeleted)
                            .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                query = query.Where(x => x.Title.Contains(searchText) || x.Description.Contains(searchText));
            }

            if (projectId.HasValue)
            {
                query = query.Where(x => x.ProjectId == projectId);
            }

            if (workItemType.HasValue)
            {
                query = query.Where(x => x.WorkItemType == workItemType);
            }

            if (employeeId.HasValue)
            {
                query = query.Where(x => x.AssignedToEmployeeId == employeeId);
            }

            if (statusId.HasValue)
            {
                query = query.Where(x => x.EmployeeTaskStatusId == statusId);
            }

            if (priorityId.HasValue)
            {
                query = query.Where(x => x.EmployeeTaskPriorityId == priorityId);
            }


            var today = CurrentUser.Today; // company-local date
            var todayStartUtc = TimeZoneInfo.ConvertTimeToUtc(today, CurrentUser.TimeZone); // CompletedDate is stored in UTC
            var todayEndUtc = todayStartUtc.AddDays(1);
            string? dashboardFilterDescription = null;


            if (!string.IsNullOrWhiteSpace(dashboardFilter))
            {
                switch (dashboardFilter.ToLower())
                {
                    case DashboardFilters.Active:

                        query = query.Where(x => x.CompletedDate == null);
                        dashboardFilterDescription = "Active Tasks";
                        break;

                    case DashboardFilters.CompletedToday:

                        query = query.Where(x =>
                            x.CompletedDate >= todayStartUtc &&
                            x.CompletedDate < todayEndUtc);
                        dashboardFilterDescription = "Completed Today";


                        break;

                    case DashboardFilters.Overdue:

                        query = query.Where(x =>
                            x.CompletedDate == null &&
                            x.DueDate.HasValue &&
                            x.DueDate.Value.Date < today);
                        dashboardFilterDescription = "Overdue Tasks";


                        break;

                    case DashboardFilters.DueToday:

                        query = query.Where(x =>
                            x.CompletedDate == null &&
                            x.DueDate.HasValue &&
                            x.DueDate.Value.Date == today);
                        dashboardFilterDescription = "Tasks Due Today";


                        break;

                    case DashboardFilters.Critical:

                        query = query.Where(x =>
                            x.EmployeeTaskPriority.Name == "Critical");
                        dashboardFilterDescription = "Critical Tasks";


                        break;
                }
                if (employeeId.HasValue)
                {
                    var employee = await _db.Employees
                        .AsNoTracking()
                        .Where(x => x.CompanyId == companyId && x.Id == employeeId)
                        .Select(x => new
                        {
                            x.FirstName,
                            x.LastName
                        })
                        .FirstOrDefaultAsync();

                    if (employee != null)
                    {
                        if (!string.IsNullOrWhiteSpace(dashboardFilterDescription))
                        {
                            dashboardFilterDescription =
                                $"{employee.FirstName} {employee.LastName}'s {dashboardFilterDescription}";
                        }
                        else
                        {
                            dashboardFilterDescription =
                                $"{employee.FirstName} {employee.LastName}'s Tasks";
                        }
                    }
                }
            }
            return (query, dashboardFilterDescription);
        }

        // Downloads the tasks matching the current filters as CSV (opens in Excel; BOM keeps non-English text intact).
        [HttpGet]
        public async Task<IActionResult> Export(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter)
        {
            var (query, _) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter);
            var rows = await query.OrderByDescending(x => x.CreatedDate).Select(x => new
            {
                x.Id, x.Title, x.WorkItemType,
                Status = x.EmployeeTaskStatus.Name,
                Priority = x.EmployeeTaskPriority.Name,
                AssignedTo = x.AssignedToEmployee != null ? x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName : "",
                Project = _db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault() ?? "",
                Sprint = x.Sprint != null ? x.Sprint.Name : "",
                x.DueDate, x.StoryPoints, x.EstimatedHours, x.ActualHours, x.RemainingHours, x.CreatedDate
            }).ToListAsync();

            var csv = new System.Text.StringBuilder();
            csv.AppendLine(CsvHelper.Row("Id", "Title", "Type", "Status", "Priority", "Assigned To", "Project", "Sprint",
                "Due Date", "Story Points", "Estimated Hours", "Actual Hours", "Remaining Hours", "Created"));
            foreach (var r in rows)
                csv.AppendLine(CsvHelper.Row(r.Id, r.Title, r.WorkItemType, r.Status, r.Priority, r.AssignedTo, r.Project, r.Sprint,
                    r.DueDate, r.StoryPoints, r.EstimatedHours, r.ActualHours, r.RemainingHours, r.CreatedDate));

            var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
            return File(bytes, "text/csv", $"tasks-{DateTime.UtcNow:yyyyMMdd}.csv");
        }

        // Hours logged per person per day for one week (Sunday-Saturday). Admins see everyone, others only themselves.
        [HttpGet]
        public async Task<IActionResult> Timesheet(DateTime? week)
        {
            var anyDay = (week ?? CurrentUser.Today).Date;
            var start = anyDay.AddDays(-(int)anyDay.DayOfWeek);
            var end = start.AddDays(7);
            ViewBag.WeekStart = start;

            var entries = _db.TimeEntries.Where(e => e.WorkDate >= start && e.WorkDate < end);
            if (!IsCompanyAdmin)
                entries = entries.Where(e => e.EmployeeId == EmployeeId);

            var rows = (await entries
                    .Join(_db.Employees, e => e.EmployeeId, emp => emp.Id, (e, emp) => new { Name = emp.FirstName + " " + emp.LastName, e.WorkDate, e.Hours })
                    .ToListAsync())
                .GroupBy(x => x.Name)
                .OrderBy(g => g.Key)
                .Select(g => (Name: g.Key, Days: Enumerable.Range(0, 7).Select(d => g.Where(x => x.WorkDate == start.AddDays(d)).Sum(x => x.Hours)).ToArray()))
                .ToList();
            return View(rows);
        }

        // Month calendar of tasks by due date. month = "yyyy-MM", default the current month.
        [HttpGet]
        public async Task<IActionResult> Calendar(string? month)
        {
            var first = DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var parsed) ? parsed : new DateTime(CurrentUser.Today.Year, CurrentUser.Today.Month, 1);
            var next = first.AddMonths(1);

            ViewBag.Month = first;
            var today = CurrentUser.Today;
            ViewBag.Today = today;
            var tasks = await _db.EmployeeTasks
                .Where(x => !x.IsDeleted && x.DueDate.HasValue && x.DueDate.Value >= first && x.DueDate.Value < next)
                .OrderBy(x => x.DueDate)
                .Select(x => new EmployeeTaskListVM
                {
                    Id = x.Id, Title = x.Title, DueDate = x.DueDate, Status = x.EmployeeTaskStatus.Name,
                    WorkItemType = x.WorkItemType, CreatedDate = x.CreatedDate,
                    IsOverDue = x.CompletedDate == null && x.DueDate < today,
                    AssignedTo = x.AssignedToEmployee != null ? x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName : ""
                })
                .ToListAsync();
            return View(tasks);
        }

        public async Task<IActionResult> Index(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, int page = 1)
        {
            var companyId = CompanyId;

            var (query, dashboardFilterDescription) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter);
            const int pageSize = 25;
            int totalTasks = await query.CountAsync();
            int totalPages = Math.Max(1, (int)Math.Ceiling(totalTasks / (double)pageSize));
            page = Math.Clamp(page, 1, totalPages);

            var today = CurrentUser.Today;
            var tasks = await query.OrderByDescending(x => x.CreatedDate)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .Select(x => new EmployeeTaskListVM
            {
                Id = x.Id,
                Title = x.Title,
                AssignedTo = x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName,
                Priority = x.EmployeeTaskPriority.Name,
                Status = x.EmployeeTaskStatus.Name,
                WorkItemType = x.WorkItemType,
                DueDate = x.DueDate,
                IsOverDue = x.CompletedDate == null && x.DueDate < today,
                CreatedDate = x.CreatedDate
            }).ToListAsync();

            ViewBag.Employees = await _db.Employees.Where(x => x.CompanyId == companyId).OrderBy(x => x.FirstName).ToListAsync();

            ViewBag.Statuses = await _db.EmployeeTaskStatus.Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync();

            ViewBag.Priorities = await _db.TaskPriorities.Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.DisplayOrder).ToListAsync();
            ViewBag.Projects = await _db.Projects.Where(x => !x.IsDeleted).OrderBy(x => x.Name).ToListAsync();

            return View(new TaskIndexVM
            {
                SearchText = searchText,
                EmployeeId = employeeId,
                StatusId = statusId,
                PriorityId = priorityId,
                ProjectId = projectId,
                WorkItemType = workItemType,

                DashboardFilter = dashboardFilter,
                DashboardFilterDescription = dashboardFilterDescription,

                Tasks = tasks,
                Page = page,
                TotalPages = totalPages
            });
        }
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Create(int? projectId, int? sprintId, string? returnUrl)
        {
            await LoadDropdowns();

            return View(new EmployeeTaskDataVM
            {
                ProjectId = projectId,
                SprintId = sprintId,
                ReturnUrl = returnUrl
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Create(EmployeeTaskDataVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(vm);
            }

            var defaultStatus = await _db.EmployeeTaskStatus.Where(x => x.CompanyId == CompanyId && x.IsDefault && x.IsActive).FirstOrDefaultAsync();

            if (defaultStatus == null)
            {
                TempData["Error"] = "No default task status has been configured.";
                await LoadDropdowns();
                return View(vm);
            }
            var employeeTask = new EmployeeTask
            {
                Title = vm.Title,

                Description = vm.Description,

                ProjectId = vm.ProjectId,

                SprintId = vm.SprintId,

                CompanyId = CompanyId,

                CreatedByEmployeeId = EmployeeId,

                AssignedToEmployeeId = vm.AssignedToEmployeeId,

                EmployeeTaskPriorityId = vm.EmployeeTaskPriorityId,

                EmployeeTaskStatusId = defaultStatus.Id,

                DueDate = vm.DueDate,

                EstimatedHours = vm.EstimatedHours,
                StoryPoints = vm.StoryPoints,
                RemainingHours = vm.RemainingHours,
                ParentTaskId = vm.ParentTaskId,
                WorkItemType = vm.WorkItemType,

                CreatedDate = DateTime.UtcNow,

                IsDeleted = false
            };

            _db.EmployeeTasks.Add(employeeTask);

            await _db.SaveChangesAsync();
            await _activityService.AddActivityAsync(employeeTask.Id, EmployeeId, TaskActivityTypes.Created, $"Task '{employeeTask.Title}' was created.");

            if (employeeTask.AssignedToEmployeeId.Value != EmployeeId)
            {
                var notificationRequest = new NotificationRequest
                {
                    CompanyId = CompanyId,
                    Title = "New Task Assigned",
                    Message = $"You have been assigned the task '{employeeTask.Title}'.",
                    NotificationType = NotificationType.TaskAssigned,
                    ReferenceType = ReferenceType.Task,
                    ReferenceId = employeeTask.Id,
                    Priority = NotificationPriority.Normal,
                    CreatedBy = EmployeeId
                };
                await _notificationService.CreateNotificationAsync(notificationRequest, new[] { employeeTask.AssignedToEmployeeId.Value });
            }

            TempData["Success"] = "Task created successfully.";
            if (Url.IsLocalUrl(vm.ReturnUrl)) // never redirect to another site
            {
                return Redirect(vm.ReturnUrl);
            }

            return RedirectToAction(nameof(Index));
        }

        private async Task LoadDropdowns()
        {
            var companyId = CompanyId;

            ViewBag.Employees = await _db.Employees.Where(x => x.CompanyId == companyId).OrderBy(x => x.FirstName)
                                            .ToListAsync();
            ViewBag.Priorities = await _db.TaskPriorities.Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.DisplayOrder)
                                             .ToListAsync();
            ViewBag.ParentTasks = await _db.EmployeeTasks.Where(x => !x.IsDeleted).OrderBy(x => x.Title)
                                             .Select(x => new { x.Id, x.Title }).ToListAsync();
        }

        // True if making parentId the parent of taskId would put the task under itself.
        private async Task<bool> CreatesCycleAsync(int taskId, int? parentId)
        {
            for (int depth = 0; parentId.HasValue && depth < 100; depth++)
            {
                if (parentId == taskId)
                    return true;
                parentId = await _db.EmployeeTasks.Where(x => x.Id == parentId).Select(x => x.ParentTaskId).FirstOrDefaultAsync();
            }
            return false;
        }

        [HttpGet]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Edit(int id, string? returnUrl)
        {
            var companyId = CompanyId;

            var task = await _db.EmployeeTasks
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.CompanyId == companyId &&
                    !x.IsDeleted);

            if (task == null)
                return NotFound();

            await LoadDropdowns();

            var vm = new EmployeeTaskDataVM
            {
                Id = task.Id,
                Title = task.Title,
                Description = task.Description,
                AssignedToEmployeeId = task.AssignedToEmployeeId ?? 0,
                EmployeeTaskPriorityId = task.EmployeeTaskPriorityId,
                DueDate = task.DueDate,
                EstimatedHours = task.EstimatedHours,
                StoryPoints = task.StoryPoints,
                RemainingHours = task.RemainingHours,
                ParentTaskId = task.ParentTaskId,
                WorkItemType = task.WorkItemType,
                ReturnUrl = returnUrl,
                ProjectId = task.ProjectId,
                SprintId = task.SprintId
            };

            return View(vm);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Edit(EmployeeTaskDataVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(vm);
            }
            var companyId = CompanyId;

            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == vm.Id && x.CompanyId == companyId && !x.IsDeleted);

            if (task == null)
                return NotFound();

            var oldAssignedEmployeeId = task.AssignedToEmployeeId;
            var oldPriorityId = task.EmployeeTaskPriorityId;
            var oldDueDate = task.DueDate;

            task.Title = vm.Title;
            task.Description = vm.Description;
            task.AssignedToEmployeeId = vm.AssignedToEmployeeId;
            task.EmployeeTaskPriorityId = vm.EmployeeTaskPriorityId;
            task.DueDate = vm.DueDate;
            task.EstimatedHours = vm.EstimatedHours;
            task.StoryPoints = vm.StoryPoints;
            task.RemainingHours = vm.RemainingHours;
            if (await CreatesCycleAsync(task.Id, vm.ParentTaskId))
            {
                ModelState.AddModelError(nameof(vm.ParentTaskId), "A task can't be placed under itself or one of its own sub-tasks.");
                await LoadDropdowns();
                return View(vm);
            }
            task.ParentTaskId = vm.ParentTaskId;
            task.WorkItemType = vm.WorkItemType;
            task.UpdatedDate = DateTime.UtcNow;
            task.SprintId = vm.SprintId == 0 ? null : vm.SprintId;
            task.ProjectId = vm.ProjectId == 0 ? null : vm.ProjectId;
            await _db.SaveChangesAsync();

            await _activityService.AddActivityAsync(task.Id, EmployeeId, TaskActivityTypes.Updated, "Task details updated.");
            if (oldAssignedEmployeeId != vm.AssignedToEmployeeId)
            {
                await _activityService.AddActivityAsync(task.Id, EmployeeId, TaskActivityTypes.Assigned, "Task assignment was changed.");
                await _notificationService.CreateNotificationAsync(new NotificationRequest
                {
                    CompanyId = CompanyId,
                    Title = "Task Reassigned",
                    Message = $"You have been assigned the task '{task.Title}'.",
                    NotificationType = NotificationType.TaskAssigned,
                    ReferenceType = ReferenceType.Task,
                    ReferenceId = task.Id,
                    Priority = NotificationPriority.High
                }, new[] { vm.AssignedToEmployeeId });
            }
            if (oldDueDate != vm.DueDate)
            {
                await _notificationService.CreateNotificationAsync(
                    new NotificationRequest
                    {
                        CompanyId = CompanyId,
                        Title = "Task Due Date Updated",
                        Message = $"The due date for '{task.Title}' has been updated.",
                        NotificationType = NotificationType.TaskUpdated,
                        ReferenceType = ReferenceType.Task,
                        ReferenceId = task.Id,
                        Priority = NotificationPriority.Normal
                    }, new[] { task.AssignedToEmployeeId.Value });
            }
            if (oldPriorityId != vm.EmployeeTaskPriorityId)
            {
                var oldPriority = await _db.TaskPriorities.Where(x => x.Id == oldPriorityId).Select(x => x.Name).FirstOrDefaultAsync();

                var newPriority = await _db.TaskPriorities.Where(x => x.Id == vm.EmployeeTaskPriorityId).Select(x => x.Name).FirstOrDefaultAsync();

                await _activityService.AddActivityAsync(task.Id, EmployeeId, TaskActivityTypes.PriorityChanged, $"Priority changed from '{oldPriority}' to '{newPriority}'.");
                await _notificationService.CreateNotificationAsync(
                    new NotificationRequest
                    {
                        CompanyId = CompanyId,
                        Title = "Task Priority Updated",
                        Message = $"The priority for '{task.Title}' has been changed from '{oldPriority}' to '{newPriority}'.",
                        NotificationType = NotificationType.TaskUpdated,
                        ReferenceType = ReferenceType.Task,
                        ReferenceId = task.Id,
                        Priority = NotificationPriority.Normal
                    }, new[] { task.AssignedToEmployeeId.Value });
            }

            SuccessMessage("Task updated successfully.");

            if (Url.IsLocalUrl(vm.ReturnUrl)) // never redirect to another site
            {
                return Redirect(vm.ReturnUrl);
            }
            return RedirectToAction(nameof(Index));

        }
        public async Task<IActionResult> Details(long id)
        {
            var companyId = CompanyId;

            var task = await _db.EmployeeTasks
                .Include(x => x.AssignedToEmployee)
                .Include(x => x.CreatedByEmployee)
                .Include(x => x.EmployeeTaskStatus)
                .Include(x => x.EmployeeTaskPriority)
                .Include(x => x.Comments)
                    .ThenInclude(c => c.CreatedByEmployee)
                .Where(x =>
                    x.CompanyId == companyId &&
                    !x.IsDeleted &&
                    x.Id == id)
                .Select(x => new TaskDetailsVM
                {
                    Id = x.Id,

                    Title = x.Title,

                    Description = x.Description,

                    AssignedTo =
                        x.AssignedToEmployee.FirstName + " " +
                        x.AssignedToEmployee.LastName,

                    CreatedBy =
                        x.CreatedByEmployee.FirstName + " " +
                        x.CreatedByEmployee.LastName,

                    Priority = x.EmployeeTaskPriority.Name,
                    PriorityColor = x.EmployeeTaskPriority.ColorCode,

                    Status = x.EmployeeTaskStatus.Name,
                    StatusColor = x.EmployeeTaskStatus.ColorCode,

                    DueDate = x.DueDate,

                    EstimatedHours = x.EstimatedHours,

                    ActualHours = x.ActualHours,
                    StoryPoints = x.StoryPoints,
                    RemainingHours = x.RemainingHours,
                    ParentTaskId = x.ParentTaskId,
                    WorkItemType = x.WorkItemType,
                    ParentTaskTitle = x.ParentTask != null ? x.ParentTask.Title : null,
                    SubTasks = x.SubTasks.Where(s => !s.IsDeleted).OrderBy(s => s.Title)
                        .Select(s => new EmployeeTaskListVM { Id = s.Id, Title = s.Title, Status = s.EmployeeTaskStatus.Name })
                        .ToList(),

                    CreatedDate = x.CreatedDate,

                    CompletedDate = x.CompletedDate,
                    Comments = x.Comments.OrderByDescending(c => c.CreatedDate).Select(c => new TaskCommentListVM
                    {
                        EmployeeName = c.CreatedByEmployee.FirstName + " " + c.CreatedByEmployee.LastName,
                        Comment = c.Comment,
                        CreatedDate = c.CreatedDate
                    }).ToList(),
                    Activities = x.Activities.OrderByDescending(a => a.CreatedDate).Select(a => new TaskActivityVM
                    {
                        EmployeeName =
                            a.Employee.FirstName + " " +
                            a.Employee.LastName,

                        ActivityType = a.ActivityType,

                        Description = a.Description,

                        CreatedDate = a.CreatedDate
                    })
                    .ToList()
                })
                .FirstOrDefaultAsync();

            if (task == null)
                return NotFound();

            task.Attachments = await _taskAttachmentService.GetTaskAttachmentsAsync(id, CompanyId);

            ViewBag.Statuses = await _db.EmployeeTaskStatus.Where(x => x.CompanyId == CompanyId && x.IsActive)
                                    .OrderBy(x => x.DisplayOrder).ToListAsync();
            // For "Notify people" on the comment form (company filter applies).
            ViewBag.MentionEmployees = await _db.Employees.Where(x => x.Id != EmployeeId)
                                    .OrderBy(x => x.FirstName).Select(x => new { x.Id, Name = x.FirstName + " " + x.LastName })
                                    .ToListAsync();

            return View(task);
        }

        // Adds worked hours: Actual goes up, Remaining goes down (never below 0); the history records who logged what.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> LogTime(int taskId, decimal hours)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == taskId && !x.IsDeleted);
            if (task == null)
                return NotFound();

            if (hours < 0.25m || hours > 24)
            {
                ErrorMessage("Log between 0.25 and 24 hours at a time.");
                return RedirectToAction(nameof(Details), new { id = taskId });
            }

            if (EmployeeId <= 0)
            {
                ErrorMessage("Only employees can log time.");
                return RedirectToAction(nameof(Details), new { id = taskId });
            }

            task.ActualHours = (task.ActualHours ?? 0) + hours;
            if (task.RemainingHours.HasValue)
                task.RemainingHours = Math.Max(0, task.RemainingHours.Value - hours);
            task.UpdatedDate = DateTime.UtcNow;
            _db.TimeEntries.Add(new TimeEntry
            {
                CompanyId = task.CompanyId, EmployeeTaskId = task.Id, EmployeeId = EmployeeId,
                Hours = hours, WorkDate = CurrentUser.Today
            });
            await _db.SaveChangesAsync();

            await _activityService.AddActivityAsync(task.Id, EmployeeId, TaskActivityTypes.TimeLogged,
                $"Logged {hours:0.##}h (total {task.ActualHours:0.##}h).");

            SuccessMessage($"Logged {hours:0.##}h.");
            return RedirectToAction(nameof(Details), new { id = taskId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> AddComment(TaskCommentVM vm)
        {
            if (!ModelState.IsValid)
                return RedirectToAction(nameof(Details), new { id = vm.TaskId });

            var task = await _db.EmployeeTasks
                .FirstOrDefaultAsync(x =>
                    x.Id == vm.TaskId &&
                    x.CompanyId == CompanyId);

            if (task == null)
                return NotFound();

            var comment = new TaskComment
            {
                CompanyId = task.CompanyId,
                EmployeeTaskId = vm.TaskId,
                CreatedByEmployeeId = EmployeeId,
                Comment = vm.Comment,
                CreatedDate = DateTime.UtcNow
            };

            _db.TaskComments.Add(comment);

            await _db.SaveChangesAsync();

            var employee = await _db.Employees
                .FirstOrDefaultAsync(x => x.Id == EmployeeId);

            var employeeName = employee?.GetFullName();

            // Only real employees of this company (the company filter applies), never yourself.
            var mentioned = await _db.Employees
                .Where(x => vm.MentionedEmployeeIds.Contains(x.Id) && x.Id != EmployeeId)
                .Select(x => x.Id)
                .ToListAsync();

            if (mentioned.Any())
            {
                await _notificationService.CreateNotificationAsync(
                    new NotificationRequest
                    {
                        CompanyId = CompanyId,
                        Title = "You were mentioned",
                        Message = $"{employeeName} mentioned you in a comment on '{task.Title}': {vm.Comment}",
                        NotificationType = NotificationType.Mention,
                        ReferenceType = ReferenceType.Task,
                        ReferenceId = task.Id,
                        Priority = NotificationPriority.Normal
                    },
                    mentioned);
            }

            // Creator and assignee get the usual notice, unless they were already mentioned.
            var recipients = new HashSet<int>();

            if (task.CreatedByEmployeeId != EmployeeId)
            {
                recipients.Add(task.CreatedByEmployeeId);
            }

            if (task.AssignedToEmployeeId is int assignee && assignee != EmployeeId)
            {
                recipients.Add(assignee);
            }

            recipients.ExceptWith(mentioned);

            if (recipients.Any())
            {

                await _notificationService.CreateNotificationAsync(
                    new NotificationRequest
                    {
                        CompanyId = CompanyId,
                        Title = "New Comment",
                        Message = $"{employeeName} commented on the task '{task.Title}'.",
                        NotificationType = NotificationType.CommentAdded,
                        ReferenceType = ReferenceType.Task,
                        ReferenceId = task.Id,
                        Priority = NotificationPriority.Normal
                    },
                    recipients);
            }
            SuccessMessage("Comment added successfully.");

            return RedirectToAction(nameof(Details), new { id = vm.TaskId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> UploadAttachment(UploadTaskAttachmentsRequest request)
        {
            if (!ModelState.IsValid)
                return RedirectToAction(nameof(Details), new { id = request.TaskId });

            try
            {
                request.CompanyId = CompanyId;
                request.EmployeeId = EmployeeId;

                var attachments = await _taskAttachmentService.UploadAsync(request);

                await _activityService.AddActivityAsync(
                    request.TaskId,
                    EmployeeId,
                    TaskActivityTypes.AttachmentUploaded,
                    $"Uploaded {attachments.Count} attachment(s).");

                SuccessMessage($"{attachments.Count} attachment(s) uploaded successfully.");
            }
            catch (TaskFlowException ex)
            {
                ErrorMessage(ex.Message);
            }
            catch (Exception)
            {
                ErrorMessage("An unexpected error occurred while uploading attachments.");
            }

            return RedirectToAction(nameof(Details), new { id = request.TaskId });
        }

        // Back to the previous page only if it was on this site; a Referer from elsewhere would be an open redirect.
        private IActionResult BackToSameSiteOrTasks()
        {
            var referer = Request.Headers.Referer.ToString();
            return Uri.TryCreate(referer, UriKind.Absolute, out var uri)
                   && uri.Host.Equals(Request.Host.Host, StringComparison.OrdinalIgnoreCase)
                   && Url.IsLocalUrl(uri.PathAndQuery)
                ? LocalRedirect(uri.PathAndQuery)
                : RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> DownloadAttachment(long attachmentId)
        {
            try
            {
                var response = await _taskAttachmentService.DownloadAsync(
                    new DownloadAttachmentRequest
                    {
                        AttachmentId = attachmentId,
                        CompanyId = CompanyId
                    });

                return File(
                    response.FileBytes,
                    response.ContentType,
                    response.FileName);
            }
            catch (TaskFlowException ex)
            {
                ErrorMessage(ex.Message);
            }
            catch (Exception)
            {
                ErrorMessage("Unable to download the selected attachment.");
            }

            return BackToSameSiteOrTasks();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> DeleteAttachment(DeleteAttachmentRequest request)
        {
            try
            {
                var attachment = await _taskAttachmentService.GetAttachmentAsync(
                    request.AttachmentId,
                    CompanyId);

                request.CompanyId = CompanyId;

                await _taskAttachmentService.DeleteAsync(request);

                await _activityService.AddActivityAsync(
                    attachment.EmployeeTaskId,
                    EmployeeId,
                    TaskActivityTypes.AttachmentDeleted,
                    $"Deleted attachment '{attachment.OriginalFileName}'.");

                SuccessMessage("Attachment deleted successfully.");

                return RedirectToAction(nameof(Details), new
                {
                    id = attachment.EmployeeTaskId
                });
            }
            catch (TaskFlowException ex)
            {
                ErrorMessage(ex.Message);
            }
            catch (Exception)
            {
                ErrorMessage("Unable to delete the attachment.");
            }

            return BackToSameSiteOrTasks();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> UpdateStatus(UpdateTaskStatusVM vm)
        {
            var task = await _db.EmployeeTasks
                .FirstOrDefaultAsync(x =>
                    x.Id == vm.TaskId &&
                    x.CompanyId == CompanyId);

            if (task == null)
                return NotFound();

            var oldStatusId = task.EmployeeTaskStatusId;

            task.EmployeeTaskStatusId = vm.StatusId;
            task.UpdatedDate = DateTime.UtcNow;

            var completedStatus = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(x => x.Id == vm.StatusId && x.CompanyId == CompanyId);

            // Set when the task becomes Completed, cleared if it is reopened (dashboard and burndown rely on it).
            bool isCompleted = completedStatus?.Name == TaskStatusNames.Completed;
            task.CompletedDate = isCompleted ? task.CompletedDate ?? DateTime.UtcNow : null;
            await _db.SaveChangesAsync();

            if (oldStatusId != task.EmployeeTaskStatusId)
            {
                var oldStatus = await _db.EmployeeTaskStatus.Where(x => x.Id == oldStatusId).Select(x => x.Name).FirstOrDefaultAsync();

                var newStatus = await _db.EmployeeTaskStatus.Where(x => x.Id == vm.StatusId).Select(x => x.Name).FirstOrDefaultAsync();

                await _activityService.AddActivityAsync(task.Id, EmployeeId, TaskActivityTypes.StatusChanged, $"Status changed from '{oldStatus}' to '{newStatus}'.");

                if (newStatus.Equals("Completed", StringComparison.OrdinalIgnoreCase))
                {
                    await _notificationService.CreateNotificationAsync(

                        new NotificationRequest
                        {
                            CompanyId = CompanyId,
                            Title = "Task Completed",
                            Message = $"The task '{task.Title}' has been completed.",
                            NotificationType = NotificationType.TaskCompleted,
                            ReferenceType = ReferenceType.Task,
                            ReferenceId = task.Id,
                            Priority = NotificationPriority.Normal
                        }, new[] { task.CreatedByEmployeeId });
                }
                else
                {
                    await _notificationService.CreateNotificationAsync(

                        new NotificationRequest
                        {
                            CompanyId = CompanyId,
                            Title = "Task Status Updated",
                            Message = $"The task '{task.Title}' status has been changed to '{newStatus}'.",
                            NotificationType = NotificationType.TaskUpdated,
                            ReferenceType = ReferenceType.Task,
                            ReferenceId = task.Id,
                            Priority = NotificationPriority.Low
                        }, new[] { task.CreatedByEmployeeId });
                }
            }



            SuccessMessage("Task status updated successfully.");

            return RedirectToAction(nameof(Details), new { id = vm.TaskId });
        }
    }
}
