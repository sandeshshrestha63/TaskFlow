using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using Xunit;

public class ReportsTests
{
    [Fact]
    public async Task Reports_CountDonePerWeek_DaysToDone_OverdueAtWeekEnd_AndHoursPerProject()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var company = new Company { Name = "Acme", TimeZoneId = "UTC" };
        db.Companies.Add(company);
        db.SaveChanges();
        var ann = new Employee { CompanyId = company.Id, FirstName = "Ann", LastName = "A", Email = "a@x" };
        var bob = new Employee { CompanyId = company.Id, FirstName = "Bob", LastName = "B", Email = "b@x" };
        var status = new EmployeeTaskStatus { CompanyId = company.Id, Name = "Pending", IsActive = true };
        var priority = new EmployeeTaskPriority { CompanyId = company.Id, Name = "Normal" };
        db.AddRange(ann, bob, status, priority);
        db.SaveChanges();
        var project = new Project
        {
            CompanyId = company.Id, Name = "Portal", StartDate = new DateTime(2026, 11, 1), CreatedByEmployeeId = ann.Id,
            ProjectStatus = new ProjectStatus { Name = "Active" },
            ProjectPriority = new ProjectPriority { Name = "Normal" }
        };
        db.Projects.Add(project);
        db.SaveChanges();

        var today = new DateTime(2026, 12, 9);           // a Wednesday; this week starts Monday Dec 7
        EmployeeTask Task(Employee who, DateTime created, DateTime? completed, DateTime? due, WorkItemType type = WorkItemType.Task)
        {
            var t = new EmployeeTask
            {
                CompanyId = company.Id, Title = "t", Description = "", ProjectId = project.Id, CreatedDate = created, CompletedDate = completed, DueDate = due,
                WorkItemType = type, CreatedByEmployeeId = ann.Id, AssignedToEmployeeId = who.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id
            };
            db.EmployeeTasks.Add(t);
            return t;
        }
        Task(ann, new DateTime(2026, 11, 28), new DateTime(2026, 12, 1, 10, 0, 0), null);                  // last week, 3.4 days
        Task(ann, new DateTime(2026, 12, 7), new DateTime(2026, 12, 8), null, WorkItemType.Bug);            // this week, 1 day
        Task(bob, new DateTime(2026, 12, 1), new DateTime(2026, 12, 8), null);                              // this week, 7 days
        Task(bob, new DateTime(2026, 11, 20), null, new DateTime(2026, 12, 3));                             // overdue since Dec 3, still open
        var late = Task(ann, new DateTime(2026, 11, 20), new DateTime(2026, 12, 8), new DateTime(2026, 12, 2)); // overdue last week, done this week
        db.SaveChanges();
        db.TimeEntries.AddRange(
            new TimeEntry { CompanyId = company.Id, EmployeeTaskId = late.Id, EmployeeId = ann.Id, Hours = 3, WorkDate = new DateTime(2026, 12, 2) },
            new TimeEntry { CompanyId = company.Id, EmployeeTaskId = late.Id, EmployeeId = bob.Id, Hours = 1.5m, WorkDate = new DateTime(2026, 12, 8) },
            new TimeEntry { CompanyId = company.Id, EmployeeTaskId = late.Id, EmployeeId = bob.Id, Hours = 9, WorkDate = new DateTime(2026, 10, 1) }); // outside the range
        db.SaveChanges();

        var service = new DashboardService(db, Mock.Of<ICurrentUserServices>());
        var vm = await service.GetReportsAsync(2, null, TimeZoneInfo.Utc, today);

        Assert.Equal(new[] { new DateTime(2026, 11, 30), new DateTime(2026, 12, 7) }, vm.WeekStarts);
        Assert.Equal(new[] { 1, 2 }, vm.DonePerPerson.Single(p => p.Person == "Ann A").Done);   // Dec 1; Dec 8 bug + late one
        Assert.Equal(new[] { 0, 1 }, vm.DonePerPerson.Single(p => p.Person == "Bob B").Done);
        Assert.Equal(2, vm.OverdueAtWeekEnd[0]);   // end of last week: Bob's open one and Ann's late one
        Assert.Equal(1, vm.OverdueAtWeekEnd[1]);   // end of this week: only Bob's
        Assert.Equal((3.4 + 1 + 7 + 18) / 4, vm.AverageDaysToDone!.Value, 1);
        Assert.Equal(1, vm.DaysToDoneByType.Single(t => t.Type == "Bug").Days, 1);
        var portal = vm.HoursPerProject.Single();
        Assert.Equal(("Portal", 4.5m), (portal.Project, portal.Hours));
        Assert.Equal(("Ann A", 3m), portal.People[0]);
    }
}
