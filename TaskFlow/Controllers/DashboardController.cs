using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;

namespace TaskFlow.Controllers
{
    [Authorize]
    public class DashboardController : BaseController
    {
        private readonly IDashboardService _dashboardService;

        public DashboardController(AppDbContext context, ICurrentUserServices currentUser, IDashboardService dashboardService)
            : base(currentUser, context)
        {
            _dashboardService = dashboardService;
        }

        public async Task<IActionResult> Index()
        {
            if (User.IsInRole(Roles.SuperAdmin))
            {
                var vm = await _dashboardService.GetSuperAdminDashboardAsync();
                return View("SuperAdmin", vm);
            }

            if (User.IsInRole(Roles.CompanyAdmin))
            {
                // "Getting started" for a new company: each step is done when what it asks for exists. Shown until all
                // are done or the admin hides it.
                var company = await _db.Companies.Where(c => c.Id == CompanyId)
                    .Select(c => new { c.OnboardingDismissed, Details = c.LogoFile != null || c.Email != null || c.PhoneNumber != null }).FirstAsync();
                if (!company.OnboardingDismissed)
                {
                    var steps = new List<(string Title, string Hint, string? Url, bool Done)>
                    {
                        ("Add your company details", "Contact details, logo, time zone and weekend days.", Url.Action("Settings", "CompanyAdmin"), company.Details),
                        ("Add your people", "Each person gets a welcome email to set things up.", Url.Action("Create", "User"), await _db.Users.CountAsync(u => u.CompanyId == CompanyId) > 1),
                        ("Create your first project", "A project holds your backlog, sprints and team.", Url.Action("Create", "Project"), await _db.Projects.AnyAsync(p => !p.IsDeleted)),
                        ("Plan a sprint", "Open the project, go to Sprints, and add one (usually 2 weeks).", Url.Action("Index", "Project"), await _db.Sprints.AnyAsync(s => !s.IsDeleted)),
                        ("Add tasks", "Create tasks, or bring in a whole set at once from a template.", Url.Action("Create", "EmployeeTask"), await _db.EmployeeTasks.AnyAsync(t => !t.IsDeleted))
                    };
                    if (steps.Any(s => !s.Done))
                        ViewBag.GettingStarted = steps;
                }

                var vm = await _dashboardService.GetCompanyDashboardAsync(CompanyId);
                return View("Company", vm);
            }

            var employeeVm = await _dashboardService.GetEmployeeDashboardAsync(CompanyId, EmployeeId);

            return View("Employee", employeeVm);
        }

        // Company admins: team reports for the last 4-26 weeks. export = done | hours | days | overdue downloads that table as CSV.
        [Authorize(Roles = Roles.CompanyAdmin)]
        public async Task<IActionResult> Reports(int weeks = 8, int? projectId = null, string? export = null)
        {
            weeks = new[] { 4, 8, 12, 26 }.Contains(weeks) ? weeks : 8;
            var vm = await _dashboardService.GetReportsAsync(weeks, projectId, CurrentUser.TimeZone, CurrentUser.Today);
            if (export != null)
            {
                var csv = new System.Text.StringBuilder();
                var weekLabels = vm.WeekStarts.Select(w => (object?)w.ToString("yyyy-MM-dd")).ToArray();
                switch (export)
                {
                    case "done":
                        csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(new object?[] { "Person" }.Concat(weekLabels).Append("Total").ToArray()));
                        foreach (var p in vm.DonePerPerson)
                            csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(new object?[] { p.Person }.Concat(p.Done.Cast<object?>()).Append(p.Done.Sum()).ToArray()));
                        break;
                    case "hours":
                        csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row("Project", "Person", "Hours"));
                        foreach (var p in vm.HoursPerProject)
                            foreach (var person in p.People)
                                csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(p.Project, person.Person, person.Hours));
                        break;
                    case "days":
                        csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row("Type", "Tasks completed", "Average days from created to done"));
                        foreach (var t in vm.DaysToDoneByType)
                            csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(t.Type, t.Count, Math.Round(t.Days, 1)));
                        break;
                    case "overdue":
                        csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row("Week starting", "Overdue at week end"));
                        for (int i = 0; i < vm.WeekStarts.Count; i++)
                            csv.AppendLine(TaskFlow.Helpers.CsvHelper.Row(weekLabels[i], vm.OverdueAtWeekEnd[i]));
                        break;
                    default:
                        return BadRequest();
                }
                var bytes = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
                return File(bytes, "text/csv", $"report-{export}-{CurrentUser.Today:yyyyMMdd}.csv");
            }
            ViewBag.Projects = await _db.Projects.Where(p => !p.IsDeleted).OrderBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
            return View(vm);
        }
    }
}