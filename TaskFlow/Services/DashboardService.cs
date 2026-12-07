using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.ViewModels.Dashboard;
using TaskFlow.ViewModels.EmployeeTask;

namespace TaskFlow.Services
{
    public class DashboardService : IDashboardService
    {
        AppDbContext _db;
        private readonly ICurrentUserServices _currentUser;

        public DashboardService(AppDbContext context, ICurrentUserServices currentUser)
        {
            _db = context;
            _currentUser = currentUser;
        }

        // CompletedDate is stored in UTC: the company's "today" as a UTC range.
        private (DateTime Start, DateTime End) TodayUtc()
        {
            var start = TimeZoneInfo.ConvertTimeToUtc(_currentUser.Today, _currentUser.TimeZone);
            return (start, start.AddDays(1));
        }

        public async Task<EmployeeDashboardVM> GetEmployeeDashboardAsync(int companyId, int employeeId)
        {
            EmployeeDashboardVM vm = new();

            DateTime today = _currentUser.Today;
            var todayUtc = TodayUtc();

            // Get Completed Status Id
            int? completedStatusId = await _db.EmployeeTaskStatus.AsNoTracking().Where(x => x.CompanyId == companyId && x.Name == "Completed").Select(x => (int?)x.Id).FirstOrDefaultAsync();

            // Get In Progress Status Id
            int? inProgressStatusId = await _db.EmployeeTaskStatus.AsNoTracking().Where(x => x.CompanyId == companyId && x.Name == "In Progress").Select(x => (int?)x.Id).FirstOrDefaultAsync();

            IQueryable<EmployeeTask> taskQuery = _db.EmployeeTasks.AsNoTracking().Where(x => x.CompanyId == companyId && x.AssignedToEmployeeId == employeeId && !x.IsDeleted);

            // Dashboard Statistics
            vm.MyTasks = await taskQuery.CountAsync();

            if (completedStatusId.HasValue)
            {
                vm.CompletedTasks = await taskQuery.CountAsync(x => x.EmployeeTaskStatusId == completedStatusId.Value);
            }

            if (inProgressStatusId.HasValue)
            {
                vm.InProgressTasks = await taskQuery.CountAsync(x => x.EmployeeTaskStatusId == inProgressStatusId.Value);
            }

            vm.DueToday = await taskQuery.CountAsync(x => x.DueDate.HasValue && x.DueDate.Value.Date == today);

            if (completedStatusId.HasValue)
            {
                vm.OverdueTasks = await taskQuery.CountAsync(x => x.DueDate.HasValue && x.DueDate.Value.Date < today && x.EmployeeTaskStatusId != completedStatusId.Value);
            }

            // My Tasks
            vm.MyTaskList = await taskQuery.OrderByDescending(x => x.DueDate.HasValue && x.DueDate.Value.Date < today && (!completedStatusId.HasValue || x.EmployeeTaskStatusId != completedStatusId.Value))
                .ThenBy(x => x.DueDate)
                .ThenByDescending(x => x.EmployeeTaskPriority.DisplayOrder)
                .Take(5)
                .Select(x => new EmployeeTaskSummaryVM
                {
                    Id = x.Id,
                    Title = x.Title,

                    Status = x.EmployeeTaskStatus.Name,
                    StatusColor = x.EmployeeTaskStatus.ColorCode,

                    Priority = x.EmployeeTaskPriority.Name,
                    PriorityColor = x.EmployeeTaskPriority.ColorCode,

                    DueDate = x.DueDate,

                    IsOverdue =
                        x.DueDate.HasValue &&
                        x.DueDate.Value.Date < today &&
                        (!completedStatusId.HasValue ||
                         x.EmployeeTaskStatusId != completedStatusId.Value),

                    AssignedBy = x.CreatedByEmployee.FirstName + " " + x.CreatedByEmployee.LastName
                })
                .ToListAsync();
            vm.FocusTask = vm.MyTaskList.FirstOrDefault();

            // Recent Activity

            vm.RecentActivities = await _db.TaskActivities.AsNoTracking().Where(x => x.EmployeeTask.CompanyId == companyId && x.EmployeeTask.AssignedToEmployeeId == employeeId)
                .OrderByDescending(x => x.CreatedDate)
                .Take(10)
                .Select(x => new DashboardActivityVM
                {
                    EmployeeName = x.Employee.FirstName + " " + x.Employee.LastName,

                    ActivityType = x.ActivityType,

                    Description = x.Description,

                    CreatedDate = x.CreatedDate,

                    TaskId = x.EmployeeTaskId,

                    TaskTitle = x.EmployeeTask.Title
                })
                .ToListAsync();
            vm.UpcomingTasks = await _db.EmployeeTasks.AsNoTracking()
                .Where(x =>
                    x.CompanyId == companyId &&
                    x.AssignedToEmployeeId == employeeId &&
                    !x.IsDeleted &&
                    x.DueDate.HasValue &&
                    x.DueDate.Value.Date >= today)
                .OrderBy(x => x.DueDate)
                .ThenByDescending(x => x.EmployeeTaskPriority.DisplayOrder)
                .Take(7)
                .Select(x => new EmployeeTaskSummaryVM
                {
                    Id = x.Id,
                    Title = x.Title,

                    Status = x.EmployeeTaskStatus.Name,
                    StatusColor = x.EmployeeTaskStatus.ColorCode,

                    Priority = x.EmployeeTaskPriority.Name,
                    PriorityColor = x.EmployeeTaskPriority.ColorCode,

                    DueDate = x.DueDate,

                    AssignedBy = x.CreatedByEmployee.FirstName + " " + x.CreatedByEmployee.LastName,

                    IsOverdue = false
                })
                .ToListAsync();
            vm.TotalDueToday = await taskQuery.CountAsync(x => x.DueDate.HasValue && x.DueDate.Value.Date == today);

            if (completedStatusId.HasValue)
            {
                vm.CompletedToday = await taskQuery.CountAsync(x =>
                    x.CompletedDate >= todayUtc.Start &&
                    x.CompletedDate < todayUtc.End &&
                    x.EmployeeTaskStatusId == completedStatusId.Value);
                vm.DoneDueToday = await taskQuery.CountAsync(x =>
                    x.DueDate.HasValue && x.DueDate.Value.Date == today &&
                    x.EmployeeTaskStatusId == completedStatusId.Value);
            }

            // Same set of tasks on both sides, so it never passes 100%. With nothing due, the view says so instead.
            vm.CompletionPercentage = vm.TotalDueToday == 0
                ? 0
                : (int)Math.Round((double)vm.DoneDueToday * 100 / vm.TotalDueToday);
            return vm;
        }

        public async Task<CompanyDashboardVM> GetCompanyDashboardAsync(int companyId)
        {
            var today = _currentUser.Today;
            var todayUtc = TodayUtc();

            var vm = new CompanyDashboardVM();

            //==========================================================
            // Statistics
            //==========================================================

            vm.TotalEmployees = await _db.Employees.AsNoTracking().CountAsync(x => x.CompanyId == companyId);

            var taskQuery = _db.EmployeeTasks.AsNoTracking().Where(x => x.CompanyId == companyId && !x.IsDeleted);

            vm.ActiveTasks = await taskQuery.CountAsync(x => x.CompletedDate == null);

            vm.CompletedToday = await taskQuery.CountAsync(x => x.CompletedDate >= todayUtc.Start && x.CompletedDate < todayUtc.End);

            vm.OverdueTasks = await taskQuery.CountAsync(x => x.CompletedDate == null && x.DueDate.HasValue && x.DueDate.Value.Date < today);

            // Not archived and still open (Planning, Active or On Hold).
            vm.ActiveProjects = await _db.Projects.AsNoTracking().CountAsync(x =>
                x.CompanyId == companyId && !x.IsDeleted &&
                x.ProjectStatus.Name != "Completed" && x.ProjectStatus.Name != "Cancelled");

            var employeeTaskSummary = await _db.Employees.Include(a => a.AssignedTasks).AsNoTracking().Where(e => e.CompanyId == companyId)
            .Select(e => new
            {
                EmployeeId = e.Id,

                EmployeeName = e.FirstName + " " + e.LastName,

                ActiveTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.CompletedDate == null),

                OverdueTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.CompletedDate == null &&
                    t.DueDate < today),

                DueTodayTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.CompletedDate == null &&
                    t.DueDate == today)
            })
            .ToListAsync();

            //==========================================================
            // Team Insights
            //==========================================================

            var completedTasks = await taskQuery
                .Where(x => x.CompletedDate.HasValue)
                .ToListAsync();

            var totalTaskCount = await taskQuery.CountAsync();

            vm.TeamInsights = new TeamInsightsVM
            {
                // Employee Statistics
                TotalEmployees = employeeTaskSummary.Count,

                EmployeesWithoutTasks = employeeTaskSummary.Count(x => x.ActiveTasks == 0),

                BalancedEmployees = employeeTaskSummary.Count(x => x.ActiveTasks > 0 && x.ActiveTasks <= 5),

                BusyEmployees = employeeTaskSummary.Count(x => x.ActiveTasks > 5 && x.ActiveTasks <= 10),

                OverloadedEmployees = employeeTaskSummary.Count(x => x.ActiveTasks > 10),

                AverageTasksPerEmployee = employeeTaskSummary.Any()
                    ? Math.Round((decimal)employeeTaskSummary.Average(x => x.ActiveTasks), 1)
                    : 0,

                // Task Statistics
                TotalActiveTasks = vm.ActiveTasks,

                TasksCompleted = completedTasks.Count,

                CompletionRate = totalTaskCount == 0
                    ? 0
                    : Math.Round((decimal)completedTasks.Count * 100 / totalTaskCount, 1),

                AverageCompletionDays = completedTasks.Any()
                    ? Math.Round(
                        (decimal)completedTasks.Average(x =>
                            (x.CompletedDate!.Value - x.CreatedDate).TotalDays),
                        1)
                    : 0
            };

            vm.EmployeesNeedingAttention = await _db.Employees.Include(a => a.AssignedTasks).AsNoTracking().Where(e => e.CompanyId == companyId).Select(e => new EmployeeAttentionVM
            {
                EmployeeId = e.Id,

                EmployeeName = e.FirstName + " " + e.LastName,

                ActiveTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.EmployeeTaskStatus.Name != "Completed"),

                OverdueTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.DueDate < _currentUser.Today &&
                    t.EmployeeTaskStatus.Name != "Completed"),

                DueTodayTasks = e.AssignedTasks.Count(t =>
                    !t.IsDeleted &&
                    t.DueDate.HasValue &&
                    t.DueDate.Value.Date == _currentUser.Today &&
                    t.EmployeeTaskStatus.Name != "Completed"),

                RemainingHours = e.AssignedTasks
                    .Where(t => !t.IsDeleted && t.EmployeeTaskStatus.Name != "Completed" && t.EmployeeTaskStatus.Name != "Cancelled")
                    .Sum(t => t.RemainingHours ?? 0)
            })
            .ToListAsync();

            foreach (var employee in vm.EmployeesNeedingAttention)
            {
                if (employee.ActiveTasks >= 10)
                {
                    employee.WorkloadLevel = "High";
                    employee.WorkloadColor = "#a8432f"; // theme brick
                }
                else if (employee.ActiveTasks >= 5)
                {
                    employee.WorkloadLevel = "Medium";
                    employee.WorkloadColor = "#9a650f"; // theme ochre
                }
                else
                {
                    employee.WorkloadLevel = "Low";
                    employee.WorkloadColor = "#3f7350"; // theme moss
                }
            }
            vm.Workload = vm.EmployeesNeedingAttention.OrderByDescending(x => x.RemainingHours).ThenByDescending(x => x.ActiveTasks).ToList();
            vm.EmployeesNeedingAttention = vm.EmployeesNeedingAttention.Where(x => x.OverdueTasks > 0 || x.ActiveTasks >= 5).OrderByDescending(x => x.OverdueTasks)
                                                .ThenByDescending(x => x.ActiveTasks).Take(5).ToList();
            vm.UpcomingDeadlines = await taskQuery.Where(x => x.CompletedDate == null && x.DueDate.HasValue && x.DueDate.Value.Date >= today)
            .OrderBy(x => x.DueDate)
            .Take(8)
            .Select(x => new UpcomingDeadlineVM
            {
                TaskId = x.Id,

                Title = x.Title,

                AssignedTo = x.AssignedToEmployee != null
                    ? x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName
                    : "Unassigned",

                Priority = x.EmployeeTaskPriority.Name,

                PriorityColor = x.EmployeeTaskPriority.ColorCode,

                DueDate = x.DueDate.Value,

                DaysRemaining = EF.Functions.DateDiffDay(today, x.DueDate.Value)
            })
            .ToListAsync();
            //==========================================================
            // Recent Activity
            //==========================================================

            vm.RecentActivities = await _db.TaskActivities
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeTask.CompanyId == companyId)
                .OrderByDescending(x => x.CreatedDate)
                .Take(10)
                .Select(x => new DashboardActivityVM
                {
                    EmployeeName = x.Employee.FirstName + " " + x.Employee.LastName,

                    ActivityType = x.ActivityType,

                    Description = x.Description,

                    CreatedDate = x.CreatedDate,

                    TaskId = x.EmployeeTaskId,

                    TaskTitle = x.EmployeeTask.Title
                })
                .ToListAsync();
            foreach (var task in vm.UpcomingDeadlines)
            {
                if (task.DaysRemaining == 0)
                    task.DueLabel = "Today";
                else if (task.DaysRemaining == 1)
                    task.DueLabel = "Tomorrow";
                else
                    task.DueLabel = $"In {task.DaysRemaining} Days";
            }
            //==========================================================
            // Tasks Requiring Attention
            //==========================================================

            vm.AttentionTasks = await taskQuery
                .Where(x =>
                    (x.CompletedDate == null &&
                     x.DueDate.HasValue &&
                     x.DueDate.Value.Date < today)

                    ||

                    (x.CompletedDate == null &&
                     x.DueDate.HasValue &&
                     x.DueDate.Value.Date == today)

                    ||

                    x.EmployeeTaskPriority.Name == "Critical")
                .OrderBy(x => x.DueDate)
                .ThenByDescending(x => x.EmployeeTaskPriority.DisplayOrder)
                .Take(10)
                .Select(x => new EmployeeTaskSummaryVM
                {
                    Id = x.Id,

                    Title = x.Title,

                    AssignedBy = x.CreatedByEmployee.FirstName + " " + x.CreatedByEmployee.LastName,
                    
                    AssignedTo = x.AssignedToEmployee != null ? x.AssignedToEmployee.FirstName + " " + x.AssignedToEmployee.LastName : "Unassigned",
                    
                    Status = x.EmployeeTaskStatus.Name,

                    StatusColor = x.EmployeeTaskStatus.ColorCode,

                    Priority = x.EmployeeTaskPriority.Name,

                    PriorityColor = x.EmployeeTaskPriority.ColorCode,

                    DueDate = x.DueDate,

                    IsOverdue = x.DueDate.HasValue &&
                                 x.DueDate.Value.Date < today &&
                                 x.CompletedDate == null,
                    DaysRemaining = (_currentUser.Now - x.DueDate).Value.Days
                })
                .ToListAsync();
            vm.QuickActions = new List<QuickActionVM>();

            // Company Admin actions
            vm.QuickActions.AddRange(new List<QuickActionVM>
{
    new QuickActionVM
    {
        Title = "Create Task",
        Description = "Assign work to employees",
        Icon = "fa-plus",
        Controller = "EmployeeTask",
        Action = "Create",
        ColorClass = "primary"
    },
    new QuickActionVM
    {
        Title = "Add Employee",
        Description = "Invite new team member",
        Icon = "fa-user-plus",
        Controller = "Employee",
        Action = "Create",
        ColorClass = "success"
    },
    new QuickActionVM
    {
        Title = "Projects",
        Description = "Manage projects",
        Icon = "fa-folder-open",
        Controller = "Project",
        Action = "Index",
        ColorClass = "info"
    },
    new QuickActionVM
    {
        Title = "Reports",
        Description = "View analytics",
        Icon = "fa-chart-column",
        Controller = "Report",
        Action = "Index",
        ColorClass = "warning"
    }
});

            return vm;
        }

        // SuperAdmin has the company filter off, so these count across every company.
        // The last `weeks` weeks (Monday to Sunday, company-local) up to the week containing `today`; the company filter applies.
        // shortcut: loads the company's tasks and time entries for the range into memory; fine for tens of thousands of
        // tasks, move the grouping into SQL if a company grows past that.
        public async Task<ReportsVM> GetReportsAsync(int weeks, int? projectId, TimeZoneInfo zone, DateTime today)
        {
            var thisMonday = today.Date.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            var vm = new ReportsVM { Weeks = weeks, ProjectId = projectId };
            vm.WeekStarts = Enumerable.Range(0, weeks).Select(i => thisMonday.AddDays(7 * (i - weeks + 1))).ToList();
            var from = vm.WeekStarts[0];
            var to = thisMonday.AddDays(7);
            DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
            int WeekOf(DateTime localDate) => (int)((localDate.Date - from).TotalDays / 7);

            var fromUtc = TimeZoneInfo.ConvertTimeToUtc(from, zone);
            var tasks = await _db.EmployeeTasks.AsNoTracking()
                .Where(t => !t.IsDeleted && (projectId == null || t.ProjectId == projectId)
                         && (t.CompletedDate == null || t.CompletedDate >= fromUtc))
                .Select(t => new
                {
                    t.CreatedDate, t.CompletedDate, t.DueDate, t.WorkItemType,
                    Assignee = t.AssignedToEmployee != null ? t.AssignedToEmployee.FirstName + " " + t.AssignedToEmployee.LastName : "Unassigned"
                })
                .ToListAsync();

            var done = tasks.Where(t => t.CompletedDate != null).Select(t => new { t, Completed = Local(t.CompletedDate!.Value) })
                .Where(x => x.Completed >= from && x.Completed < to).ToList();
            vm.DonePerPerson = done.GroupBy(x => x.t.Assignee)
                .Select(g =>
                {
                    var perWeek = new int[weeks];
                    foreach (var x in g) perWeek[WeekOf(x.Completed)]++;
                    return (g.Key, perWeek);
                })
                .OrderByDescending(p => p.perWeek.Sum()).ToList();

            var spans = done.Select(x => new { x.t.WorkItemType, Days = Math.Max(0, (x.Completed - Local(x.t.CreatedDate)).TotalDays) }).ToList();
            vm.AverageDaysToDone = spans.Count == 0 ? null : spans.Average(s => s.Days);
            vm.DaysToDoneByType = spans.GroupBy(s => s.WorkItemType)
                .Select(g => (g.Key.ToString(), g.Average(s => s.Days), g.Count()))
                .OrderByDescending(g => g.Item3).ToList();

            // Overdue at the end of week i: due before that Sunday night, created by then, and not completed by then.
            vm.OverdueAtWeekEnd = vm.WeekStarts.Select(start =>
            {
                var end = start.AddDays(7);
                return tasks.Count(t => t.DueDate != null && t.DueDate.Value.Date < end && Local(t.CreatedDate) < end
                                     && (t.CompletedDate == null || Local(t.CompletedDate.Value) >= end));
            }).ToArray();

            var hours = await _db.TimeEntries.AsNoTracking()
                .Where(e => e.WorkDate >= from && e.WorkDate < to)
                .Join(_db.EmployeeTasks, e => e.EmployeeTaskId, t => t.Id, (e, t) => new { e.Hours, e.EmployeeId, t.ProjectId })
                .Where(x => projectId == null || x.ProjectId == projectId)
                .Join(_db.Employees, x => x.EmployeeId, p => p.Id, (x, p) => new { x.Hours, x.ProjectId, Person = p.FirstName + " " + p.LastName })
                .ToListAsync();
            var projectNames = await _db.Projects.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name);
            vm.HoursPerProject = hours.GroupBy(h => h.ProjectId)
                .Select(g => (g.Key is int id && projectNames.TryGetValue(id, out var name) ? name : "No project", g.Sum(h => h.Hours),
                    g.GroupBy(h => h.Person).Select(p => (p.Key, p.Sum(h => h.Hours))).OrderByDescending(p => p.Item2).ToList()))
                .OrderByDescending(p => p.Item2).ToList();
            return vm;
        }

        public async Task<SuperAdminDashboardVM> GetSuperAdminDashboardAsync() => new SuperAdminDashboardVM
        {
            Companies = await _db.Companies.CountAsync(c => c.IsActive),
            Employees = await _db.Employees.CountAsync(),
            Tasks = await _db.EmployeeTasks.CountAsync(t => !t.IsDeleted),
            Attachments = await _db.EmployeeTaskAttachments.CountAsync(),
            LatestCompanies = await _db.Companies.OrderByDescending(c => c.CreatedAt).Take(5)
                .Select(c => new CompanySummaryVM { Id = c.Id, CompanyName = c.Name, CreatedDate = c.CreatedAt })
                .ToListAsync()
        };
    }
}
