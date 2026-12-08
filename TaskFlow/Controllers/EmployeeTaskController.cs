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
        private async Task<(IQueryable<EmployeeTask> Query, string? Description)> FilterTasksAsync(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null, bool blocked = false)
        {
            var companyId = CompanyId;

            var query = _db.EmployeeTasks.Include(x => x.AssignedToEmployee)
                            .Include(x => x.EmployeeTaskStatus)
                            .Include(x => x.EmployeeTaskPriority)
                            .Where(x => x.CompanyId == companyId && !x.IsDeleted)
                            .AsQueryable();

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                // Title, description, labels and comments (case follows the database collation: case-insensitive on SQL Server).
                var text = searchText.Trim();
                query = query.Where(x => x.Title.Contains(text) || x.Description.Contains(text)
                    || (x.Labels != null && x.Labels.Contains(text.ToLower())) || x.Comments.Any(c => c.Comment.Contains(text)));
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

            if (blocked)
                query = query.Where(x => x.BlockedBy.Any(b => !b.BlockedByTask.IsDeleted && b.BlockedByTask.CompletedDate == null));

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
        public async Task<IActionResult> Export(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null, bool blocked = false)
        {
            var (query, _) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter, label, blocked);
            var rows = await query.OrderByDescending(x => x.CreatedDate).Select(x => new
            {
                x.Id, x.Title, x.WorkItemType,
                Status = x.EmployeeTaskStatus.Name,
                Priority = x.EmployeeTaskPriority.Name,
                AssignedTo = x.AssignedToEmployee != null ? x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName : "",
                Project = _db.Projects.Where(p => p.Id == x.ProjectId).Select(p => p.Name).FirstOrDefault() ?? "",
                Sprint = x.Sprint != null ? x.Sprint.Name : "",
                x.DueDate, x.StoryPoints, x.EstimatedHours, x.ActualHours, x.RemainingHours, x.CreatedDate, x.FieldValues
            }).ToListAsync();
            var fields = await TaskFieldsAsync();   // one column per custom field, after the standard ones

            var csv = new System.Text.StringBuilder();
            csv.AppendLine(CsvHelper.Row(new object?[] { "Id", "Title", "Type", "Status", "Priority", "Assigned To", "Project", "Sprint",
                "Due Date", "Story Points", "Estimated Hours", "Actual Hours", "Remaining Hours", "Created" }
                .Concat(fields.Select(f => f.Name)).ToArray()));
            foreach (var r in rows)
            {
                var values = TaskField.ParseValues(r.FieldValues);
                csv.AppendLine(CsvHelper.Row(new object?[] { r.Id, r.Title, r.WorkItemType, r.Status, r.Priority, r.AssignedTo, r.Project, r.Sprint,
                    r.DueDate, r.StoryPoints, r.EstimatedHours, r.ActualHours, r.RemainingHours, r.CreatedDate }
                    .Concat(fields.Select(f => values.GetValueOrDefault(f.Id.ToString()))).ToArray()));
            }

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
            // Leave shown on the grid (it starts on the Sunday before the 1st and ends up to 6 days after the month).
            var gridStart = first.AddDays(-(int)first.DayOfWeek);
            var gridEnd = next.AddDays(7);
            ViewBag.Leaves = await _db.Leaves.Include(l => l.Employee)
                .Where(l => l.ToDate >= gridStart && l.FromDate < gridEnd)
                .OrderBy(l => l.FromDate).ToListAsync();
            if (IsCompanyAdmin)
                ViewBag.Employees = await _db.Employees.Where(e => e.ApplicationUser == null || e.ApplicationUser.IsActive)
                    .OrderBy(e => e.FirstName).ToListAsync();
            return View(tasks);
        }

        // Saves the current Tasks list filter under a name (same name = replaced). Max 10 a person.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveFilter(string name, string? query)
        {
            var me = await _db.Employees.FirstOrDefaultAsync(e => e.Id == EmployeeId);
            if (me == null) return NotFound();
            // Keep only the filter, never the page number.
            var clean = SavedFilter.Clean(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query));
            name = (name ?? "").Trim();
            var list = SavedFilter.Parse(me.SavedFilters).Where(f => f.Name != name).ToList();
            if (name.Length is 0 or > 40 || clean.Length is 0 or > 500)
                ErrorMessage("Give the filter a name (up to 40 characters), and pick at least one filter first.");
            else if (list.Count >= 10)
                ErrorMessage("You can keep up to 10 saved filters. Remove one first.");
            else
            {
                list.Add(new SavedFilter(name, clean));
                me.SavedFilters = System.Text.Json.JsonSerializer.Serialize(list);
                await _db.SaveChangesAsync();
                SuccessMessage($"Saved \"{name}\". It's in the sidebar under Tasks.");
            }
            return Redirect(Url.Action(nameof(Index)) + (clean.Length > 0 ? "?" + clean : ""));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteFilter(string name)
        {
            var me = await _db.Employees.FirstOrDefaultAsync(e => e.Id == EmployeeId);
            if (me == null) return NotFound();
            var list = SavedFilter.Parse(me.SavedFilters).Where(f => f.Name != name).ToList();
            me.SavedFilters = list.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(list);
            await _db.SaveChangesAsync();
            SuccessMessage("Saved filter removed.");
            return RedirectToAction(nameof(Index));
        }

        // Adds days off for yourself; a company admin can add them for anyone.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddLeave(DateTime fromDate, DateTime toDate, string? note, int? employeeId)
        {
            var who = IsCompanyAdmin && employeeId.HasValue ? employeeId.Value : EmployeeId;
            if (toDate < fromDate || (toDate - fromDate).TotalDays > 365 || !await _db.Employees.AnyAsync(e => e.Id == who))
                ErrorMessage("Pick a 'To' date on or after the 'From' date, at most a year apart.");
            else
            {
                _db.Leaves.Add(new Leave { CompanyId = CompanyId, EmployeeId = who, FromDate = fromDate.Date, ToDate = toDate.Date,
                    Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 200)] });
                await _db.SaveChangesAsync();
                SuccessMessage("Leave added.");
            }
            return RedirectToAction(nameof(Calendar), new { month = fromDate.ToString("yyyy-MM") });
        }

        // Your own leave, or anyone's for a company admin.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLeave(int id)
        {
            var leave = await _db.Leaves.FirstOrDefaultAsync(l => l.Id == id && (IsCompanyAdmin || l.EmployeeId == EmployeeId));
            if (leave == null) return NotFound();
            _db.Leaves.Remove(leave);
            await _db.SaveChangesAsync();
            SuccessMessage("Leave removed.");
            return RedirectToAction(nameof(Calendar), new { month = leave.FromDate.ToString("yyyy-MM") });
        }

        public async Task<IActionResult> Index(string? searchText, int? employeeId, int? statusId, int? priorityId, int? projectId, TaskFlow.Helpers.WorkItemType? workItemType, string? dashboardFilter, string? label = null, bool blocked = false, int page = 1)
        {
            var companyId = CompanyId;

            var (query, dashboardFilterDescription) = await FilterTasksAsync(searchText, employeeId, statusId, priorityId, projectId, workItemType, dashboardFilter, label, blocked);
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
                Repeat = x.Repeat
            }).ToListAsync();
            var waitingOn = await TaskService.WaitingOnAsync(_db, tasks.Select(t => (int)t.Id).ToList());
            foreach (var t in tasks)
                (t.WaitingOn, t.IsBlocked) = (waitingOn.GetValueOrDefault((int)t.Id), waitingOn.ContainsKey((int)t.Id));
            ViewBag.AllLabels = await AllLabelsAsync();
            ViewBag.SavedFilters = SavedFilter.Parse(await _db.Employees.Where(e => e.Id == EmployeeId).Select(e => e.SavedFilters).FirstOrDefaultAsync());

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
                Blocked = blocked,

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
            ViewBag.TaskFields = await TaskFieldsAsync();
            ViewBag.AllLabels = await AllLabelsAsync();
            ViewBag.Priorities = await _db.TaskPriorities.Where(x => x.CompanyId == companyId && x.IsActive).OrderBy(x => x.DisplayOrder)
                                             .ToListAsync();
            // "Epic · Checkout revamp", biggest kinds first, so it's clear what can contain what.
            ViewBag.ParentTasks = (await _db.EmployeeTasks.Where(x => !x.IsDeleted)
                                             .Select(x => new { x.Id, x.Title, x.WorkItemType }).ToListAsync())
                                             .OrderByDescending(x => x.WorkItemType.Level()).ThenBy(x => x.Title)
                                             .Select(x => new { x.Id, Title = $"{x.WorkItemType} · {x.Title}" }).ToList();
        }

        // The company's custom task fields (Company Settings → Custom task fields).
        private async Task<List<TaskField>> TaskFieldsAsync() =>
            TaskField.Parse(await _db.Companies.Where(c => c.Id == CompanyId).Select(c => c.TaskFields).FirstOrDefaultAsync());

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
                Repeat = task.Repeat,
                Fields = TaskField.ParseValues(task.FieldValues).ToDictionary(kv => kv.Key, kv => (string?)kv.Value),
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
                    Repeat = x.Repeat,
                    Checklist = ChecklistItem.Parse(x.Checklist),
                    FieldValues = x.FieldValues,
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
            await LoadDependenciesAsync(task);
            await LoadWatchersAsync(task);
            task.MyTimerStartedUtc = await _db.Employees.Where(e => e.Id == EmployeeId && e.TimerTaskId == (int)id).Select(e => e.TimerStartedUtc).FirstOrDefaultAsync();

            ViewBag.TaskFields = await TaskFieldsAsync();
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

        // What this task waits on, what waits on it, and the tasks it could wait on (open, same project, not linked yet).
        // IsBlocked on each linked task = that task isn't completed.
        private async Task LoadDependenciesAsync(TaskDetailsVM vm)
        {
            int id = (int)vm.Id;
            vm.BlockedBy = await _db.TaskDependencies.Where(d => d.TaskId == id && !d.BlockedByTask.IsDeleted).OrderBy(d => d.BlockedByTask.Title)
                .Select(d => new EmployeeTaskListVM { Id = d.BlockedByTaskId, Title = d.BlockedByTask.Title, Status = d.BlockedByTask.EmployeeTaskStatus.Name, WorkItemType = d.BlockedByTask.WorkItemType, IsBlocked = d.BlockedByTask.CompletedDate == null })
                .ToListAsync();
            vm.Blocking = await _db.TaskDependencies.Where(d => d.BlockedByTaskId == id && !d.Task.IsDeleted).OrderBy(d => d.Task.Title)
                .Select(d => new EmployeeTaskListVM { Id = d.TaskId, Title = d.Task.Title, Status = d.Task.EmployeeTaskStatus.Name, WorkItemType = d.Task.WorkItemType, IsBlocked = d.Task.CompletedDate == null })
                .ToListAsync();
            var projectId = await _db.EmployeeTasks.Where(x => x.Id == id).Select(x => x.ProjectId).FirstOrDefaultAsync();
            var linked = vm.BlockedBy.Select(b => (int)b.Id).Append(id).ToList();
            vm.BlockerChoices = await _db.EmployeeTasks
                .Where(x => !x.IsDeleted && x.CompletedDate == null && x.ProjectId == projectId && !linked.Contains(x.Id))
                .OrderBy(x => x.Title).Select(x => new EmployeeTaskListVM { Id = x.Id, Title = x.Title }).ToListAsync();
        }

        // After a checklist or dependency change. Posted in the background (site.js data-ajax): the fresh card, with any
        // refusal in a header for the toast. Plain form post (no script): back to the task page at that card.
        private async Task<IActionResult> TaskCardAsync(int taskId, string? error, string card)
        {
            if (Request.Headers["X-Requested-With"] != "fetch")
            {
                if (error != null)
                    ErrorMessage(error);
                return RedirectToAction(nameof(Details), null, new { id = taskId }, card);
            }
            if (error != null)
                Response.Headers["X-Message"] = Uri.EscapeDataString(error);
            var vm = new TaskDetailsVM { Id = taskId };
            if (card == "checklist")
            {
                vm.Checklist = ChecklistItem.Parse(await _db.EmployeeTasks.Where(x => x.Id == taskId && !x.IsDeleted).Select(x => x.Checklist).FirstOrDefaultAsync());
                return PartialView("_Checklist", vm);
            }
            if (card == "watch")
            {
                await LoadWatchersAsync(vm);
                return PartialView("_WatchButton", vm);
            }
            await LoadDependenciesAsync(vm);
            return PartialView("_Dependencies", vm);
        }

        private async Task LoadWatchersAsync(TaskDetailsVM vm)
        {
            var watchers = await _db.TaskWatchers.Where(w => w.TaskId == vm.Id).OrderBy(w => w.Employee.FirstName)
                .Select(w => new { w.EmployeeId, Name = w.Employee.FirstName + " " + w.Employee.LastName }).ToListAsync();
            vm.IsWatching = watchers.Any(w => w.EmployeeId == EmployeeId);
            vm.Watchers = watchers.Select(w => w.Name).ToList();
        }

        // Task list "with selected". Goes back to the same filtered list.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> BulkUpdate(int[] ids, int? statusId, int? assigneeId, string? addLabel, string? removeLabel, string? returnUrl)
        {
            var (error, changed) = await _tasks.BulkUpdateAsync(ids, statusId, assigneeId, addLabel, removeLabel);
            if (error != null)
                ErrorMessage(error);
            else
                SuccessMessage(changed == 0 ? "Nothing needed changing." : $"Updated {changed} task(s).");
            return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> StartTimer(int taskId)
        {
            if (await _tasks.StartTimerAsync(taskId) is string error)
                ErrorMessage(error);
            return RedirectToAction(nameof(Details), new { id = taskId });
        }

        // From the task page or the top bar; goes back to the page it came from.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> StopTimer(string? returnUrl)
        {
            var (error, logged, taskId) = await _tasks.StopTimerAsync();
            if (error != null)
                ErrorMessage(error);
            else
                SuccessMessage(logged > 0 ? $"Timer stopped: logged {logged:0.##}h." : "Timer stopped. Under 5 minutes, so nothing was logged.");
            return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl)
                : taskId is int id ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
        }

        // Templates page: every saved set of tasks, each with a form to create it in a project (projectId preselects one).
        [HttpGet]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Templates(int? projectId)
        {
            ViewBag.ProjectId = projectId;
            ViewBag.Projects = await _db.Projects.Where(p => !p.IsDeleted).OrderBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
            ViewBag.Employees = await _db.Employees.OrderBy(e => e.FirstName).Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName }).ToListAsync();
            return View(await _db.TaskTemplates.OrderBy(t => t.Name).ToListAsync());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> SaveAsTemplate(int taskId, string? name)
        {
            if (await _tasks.SaveAsTemplateAsync(taskId, name) is string error)
            {
                ErrorMessage(error);
                return RedirectToAction(nameof(Details), new { id = taskId });
            }
            SuccessMessage($"Saved the template '{name!.Trim()}'. Use it from a project's backlog (From template).");
            return RedirectToAction(nameof(Templates));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> UseTemplate(int templateId, int projectId, int assigneeId)
        {
            var (error, created) = await _tasks.CreateFromTemplateAsync(templateId, projectId, assigneeId);
            if (error != null)
            {
                ErrorMessage(error);
                return RedirectToAction(nameof(Templates), new { projectId });
            }
            SuccessMessage($"Created {created} task(s) in the backlog.");
            return RedirectToAction("Details", "Project", new { id = projectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> DeleteTemplate(int id)
        {
            var template = await _db.TaskTemplates.FirstOrDefaultAsync(t => t.Id == id);
            if (template != null)
            {
                _db.TaskTemplates.Remove(template);
                await _db.SaveChangesAsync();
                SuccessMessage($"Deleted the template '{template.Name}'. Tasks already created from it are unchanged.");
            }
            return RedirectToAction(nameof(Templates));
        }

        // Anyone who can see the task can follow it; it only affects their own notifications.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleWatch(int taskId) =>
            await TaskCardAsync(taskId, await _tasks.ToggleWatchAsync(taskId), "watch");

        // op: add, toggle or remove (TaskService.ChecklistAsync).
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> Checklist(int taskId, string op, int index, string? text) =>
            await TaskCardAsync(taskId, await _tasks.ChecklistAsync(taskId, op, index, text), "checklist");

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> AddBlocker(int taskId, int blockerId) =>
            await TaskCardAsync(taskId, await _tasks.AddBlockerAsync(taskId, blockerId), "dependencies");

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> RemoveBlocker(int taskId, int blockerId) =>
            await TaskCardAsync(taskId, await _tasks.RemoveBlockerAsync(taskId, blockerId), "dependencies");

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
        // Opens an image or PDF attachment in the browser (thumbnails and "View" on the task page). Files that aren't really
        // an image or PDF are downloaded instead (FileHelper.PreviewContentType), so an upload can never run in our site.
        [HttpGet]
        public async Task<IActionResult> PreviewAttachment(long attachmentId)
        {
            try
            {
                var file = await _taskAttachmentService.DownloadAsync(new DownloadAttachmentRequest { AttachmentId = attachmentId, CompanyId = CompanyId });
                if (FileHelper.PreviewContentType(file.FileBytes) is not string type)
                    return File(file.FileBytes, "application/octet-stream", file.FileName);
                Response.Headers.CacheControl = "private, max-age=3600";
                Response.Headers.ContentDisposition = $"inline; filename*=UTF-8''{Uri.EscapeDataString(file.FileName)}";
                return File(file.FileBytes, type);
            }
            catch (TaskFlowException)
            {
                return NotFound();
            }
        }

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
