using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.ViewModels;
using TaskFlow.ViewModels.EmployeeTask;
using TaskFlow.Exceptions;
using TaskFlow.Services;
using TaskFlow.ViewModels.Requests.Attachments;
using TaskFlow.Helpers;
using TaskFlow.Extensions;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Permissions.TasksView)]
    public class EmployeeTaskController : BaseController
    {
        // Reading and showing tasks lives here; every change to a task goes through TaskService.
        private readonly ITaskActivityService _activityService;
        private readonly ITaskAttachmentService _taskAttachmentService;
        private readonly TaskService _tasks;

        public EmployeeTaskController(ICurrentUserServices currentUser, TaskService tasks, ITaskActivityService activityService, ITaskAttachmentService taskAttachmentService, AppDbContext db) : base(currentUser, db)
        {
            _activityService = activityService;
            _taskAttachmentService = taskAttachmentService;
            _tasks = tasks;
        }
        // Tasks list filters, shared by the list and the CSV export.
        private async Task<(IQueryable<EmployeeTask> Query, string? Description)> FilterTasksAsync(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null)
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

            // Whole label only: Labels is stored as ",frontend,urgent,".
            if (!string.IsNullOrWhiteSpace(label))
            {
                var wrapped = "," + label.Trim().ToLowerInvariant() + ",";
                query = query.Where(x => x.Labels != null && x.Labels.Contains(wrapped));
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
        public async Task<IActionResult> Export(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null)
        {
            var (query, _) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter, label);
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

        public async Task<IActionResult> Index(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null, int page = 1)
        {
            var companyId = CompanyId;

            var (query, dashboardFilterDescription) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter, label);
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
                CreatedDate = x.CreatedDate,
                Labels = x.Labels,
                IsBlocked = x.BlockedBy.Any(b => !b.BlockedByTask.IsDeleted && b.BlockedByTask.CompletedDate == null)
            }).ToListAsync();
            ViewBag.AllLabels = await AllLabelsAsync();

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
                Label = label,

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
            if (ModelState.IsValid && await _tasks.CreateAsync(vm) is string error)
                ModelState.AddModelError(string.Empty, error);
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(vm);
            }

            SuccessMessage("Task created successfully.");
            return Url.IsLocalUrl(vm.ReturnUrl) ? Redirect(vm.ReturnUrl) : RedirectToAction(nameof(Index)); // never to another site
        }

        private async Task LoadDropdowns()
        {
            var companyId = CompanyId;

            ViewBag.Employees = await _db.Employees.Where(x => x.CompanyId == companyId).OrderBy(x => x.FirstName)
                                            .ToListAsync();
            ViewBag.AllLabels = await AllLabelsAsync();
            ViewBag.Priorities = await _db.TaskPriorities.Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.DisplayOrder)
                                             .ToListAsync();
            // "Epic · Checkout revamp", biggest kinds first, so it's clear what can contain what.
            ViewBag.ParentTasks = (await _db.EmployeeTasks.Where(x => !x.IsDeleted)
                                             .Select(x => new { x.Id, x.Title, x.WorkItemType }).ToListAsync())
                                             .OrderByDescending(x => x.WorkItemType.Level()).ThenBy(x => x.Title)
                                             .Select(x => new { x.Id, Title = $"{x.WorkItemType} · {x.Title}" }).ToList();
        }

        // Every label in use in the company, for suggestions on the form and the filters.
        private async Task<List<string>> AllLabelsAsync() =>
            (await _db.EmployeeTasks.Where(x => !x.IsDeleted && x.Labels != null).Select(x => x.Labels).Distinct().ToListAsync())
                .SelectMany(EmployeeTask.LabelList).Distinct().OrderBy(l => l).ToList();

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
                Labels = string.Join(", ", EmployeeTask.LabelList(task.Labels)),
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
            if (ModelState.IsValid && await _tasks.UpdateAsync(vm) is string error)
                ModelState.AddModelError(string.Empty, error);
            if (!ModelState.IsValid)
            {
                await LoadDropdowns();
                return View(vm);
            }

            SuccessMessage("Task updated successfully.");
            return Url.IsLocalUrl(vm.ReturnUrl) ? Redirect(vm.ReturnUrl) : RedirectToAction(nameof(Index)); // never to another site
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
                        .Select(s => new EmployeeTaskListVM { Id = s.Id, Title = s.Title, Status = s.EmployeeTaskStatus.Name, WorkItemType = s.WorkItemType })
                        .ToList(),

                    CreatedDate = x.CreatedDate,

                    CompletedDate = x.CompletedDate,
                    Labels = x.Labels,
                    Checklist = ChecklistItem.Parse(x.Checklist),
                    BlockedBy = x.BlockedBy.Where(d => !d.BlockedByTask.IsDeleted).OrderBy(d => d.BlockedByTask.Title)
                        .Select(d => new EmployeeTaskListVM { Id = d.BlockedByTaskId, Title = d.BlockedByTask.Title, Status = d.BlockedByTask.EmployeeTaskStatus.Name, WorkItemType = d.BlockedByTask.WorkItemType, IsBlocked = d.BlockedByTask.CompletedDate == null })
                        .ToList(),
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
            if (task.SubTasks.Count > 0)
                (task.RollupDone, task.RollupTotal) = await _tasks.RollupAsync((int)id);

            // Waiting on this task (IsBlocked here = that task isn't completed).
            task.Blocking = await _db.TaskDependencies.Where(d => d.BlockedByTaskId == id && !d.Task.IsDeleted).OrderBy(d => d.Task.Title)
                .Select(d => new EmployeeTaskListVM { Id = d.TaskId, Title = d.Task.Title, Status = d.Task.EmployeeTaskStatus.Name, WorkItemType = d.Task.WorkItemType, IsBlocked = d.Task.CompletedDate == null })
                .ToListAsync();
            // "Waits on" choices: open tasks of the same project (or every open task when it has no project), not already linked.
            var projectId = await _db.EmployeeTasks.Where(x => x.Id == id).Select(x => x.ProjectId).FirstAsync();
            var linked = task.BlockedBy.Select(b => (int)b.Id).Append((int)id).ToList();
            ViewBag.BlockerChoices = await _db.EmployeeTasks
                .Where(x => !x.IsDeleted && x.CompletedDate == null && x.ProjectId == projectId && !linked.Contains(x.Id))
                .OrderBy(x => x.Title).Select(x => new { x.Id, x.Title }).ToListAsync();

            ViewBag.Statuses = await _db.EmployeeTaskStatus.Where(x => x.CompanyId == CompanyId && x.IsActive)
                                    .OrderBy(x => x.DisplayOrder).ToListAsync();
            // For "Notify people" on the comment form (company filter applies).
            ViewBag.MentionEmployees = await _db.Employees.Where(x => x.Id != EmployeeId)
                                    .OrderBy(x => x.FirstName).Select(x => new { x.Id, Name = x.FirstName + " " + x.LastName })
                                    .ToListAsync();

            return View(task);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> LogTime(int taskId, decimal hours)
        {
            if (await _tasks.LogTimeAsync(taskId, hours) is string error)
                ErrorMessage(error);
            else
                SuccessMessage($"Logged {hours:0.##}h.");
            return RedirectToAction(nameof(Details), new { id = taskId });
        }

        // op: add, toggle or remove (TaskService.ChecklistAsync).
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Checklist(int taskId, string op, int index, string? text)
        {
            var error = await _tasks.ChecklistAsync(taskId, op, index, text);
            if (Request.Headers["X-Requested-With"] != "fetch")
            {
                if (error != null)
                    ErrorMessage(error);
                return RedirectToAction(nameof(Details), null, new { id = taskId }, "checklist");
            }

            // Posted in the background (site.js data-ajax): answer with the fresh card; a refusal travels in a header for the toast.
            var checklist = await _db.EmployeeTasks.Where(x => x.Id == taskId && !x.IsDeleted).Select(x => x.Checklist).FirstOrDefaultAsync();
            if (error != null)
                Response.Headers["X-Message"] = Uri.EscapeDataString(error);
            return PartialView("_Checklist", new TaskDetailsVM { Id = taskId, Checklist = ChecklistItem.Parse(checklist) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> AddBlocker(int taskId, int blockerId)
        {
            if (await _tasks.AddBlockerAsync(taskId, blockerId) is string error)
                ErrorMessage(error);
            return RedirectToAction(nameof(Details), null, new { id = taskId }, "dependencies");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> RemoveBlocker(int taskId, int blockerId)
        {
            if (await _tasks.RemoveBlockerAsync(taskId, blockerId) is string error)
                ErrorMessage(error);
            return RedirectToAction(nameof(Details), null, new { id = taskId }, "dependencies");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> AddComment(TaskCommentVM vm)
        {
            if (ModelState.IsValid)
            {
                if (await _tasks.AddCommentAsync(vm) is string error)
                    ErrorMessage(error);
                else
                    SuccessMessage("Comment added successfully.");
            }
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
            var (error, _) = await _tasks.ChangeStatusAsync((int)vm.TaskId, vm.StatusId);
            if (error != null)
                ErrorMessage(error);
            else
                SuccessMessage("Task status updated successfully.");
            return RedirectToAction(nameof(Details), new { id = vm.TaskId });
        }
    }
}
