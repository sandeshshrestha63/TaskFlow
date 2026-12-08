using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Exceptions;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.SeedData;
using TaskFlow.Services;
using Xunit;

public class SprintCompleteTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly SprintService _service;
    private int _active, _planning;
    private readonly Dictionary<string, int> _taskIds = new();

    public SprintCompleteTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        InitialSeeder.InitializeAsync(_db).GetAwaiter().GetResult(); // sprint/project statuses, same ids as the app

        var company = new Company { Name = "A" };
        _db.Companies.Add(company);
        _db.SaveChanges();
        var emp = new Employee { CompanyId = company.Id, FirstName = "a", LastName = "a", Email = "a@a" };
        var priority = new EmployeeTaskPriority { CompanyId = company.Id, Name = "p" };
        _db.AddRange(emp, priority);
        foreach (var name in new[] { "In Progress", "Completed", "Cancelled" })
            _db.EmployeeTaskStatus.Add(new EmployeeTaskStatus { CompanyId = company.Id, Name = name, ColorCode = "#000", IsActive = true });
        _db.SaveChanges();

        var project = new Project
        {
            CompanyId = company.Id, Name = "P", CreatedByEmployeeId = emp.Id, CreatedDate = DateTime.UtcNow,
            ProjectStatusId = _db.ProjectStatus.First().Id, ProjectPriorityId = _db.ProjectPriorities.First().Id
        };
        _db.Projects.Add(project);
        _db.SaveChanges();

        Sprint NewSprint(string name, int status) => new()
        {
            CompanyId = company.Id, ProjectId = project.Id, Name = name, SprintStatusId = status,
            StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(14),
            CreatedAt = DateTime.UtcNow, CreatedByEmployeeId = emp.Id
        };
        var active = NewSprint("S1", SprintStatusConstants.Active);
        var planning = NewSprint("S2", SprintStatusConstants.Planning);
        _db.Sprints.AddRange(active, planning);
        _db.SaveChanges();
        (_active, _planning) = (active.Id, planning.Id);

        // One task per status, all in the active sprint.
        foreach (var status in _db.EmployeeTaskStatus.ToList())
        {
            var task = new EmployeeTask
            {
                CompanyId = company.Id, Title = status.Name, Description = "", SprintId = _active, ProjectId = project.Id,
                CreatedByEmployeeId = emp.Id, EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id,
                CreatedDate = DateTime.UtcNow
            };
            _db.EmployeeTasks.Add(task);
            _db.SaveChanges();
            _taskIds[status.Name] = task.Id;
        }

        _service = new SprintService(_db, null!, Mock.Of<ICurrentUserServices>(u => u.EmployeeId == emp.Id), null!);
    }

    private int? SprintOf(string taskTitle) =>
        _db.EmployeeTasks.AsNoTracking().Single(t => t.Id == _taskIds[taskTitle]).SprintId;

    [Fact]
    public async Task Complete_ToBacklog_MovesOnlyUnfinishedTasks()
    {
        int moved = await _service.CompleteAsync(_active, null);

        Assert.Equal(1, moved);
        Assert.Null(SprintOf("In Progress"));
        Assert.Equal(_active, SprintOf("Completed"));
        Assert.Equal(_active, SprintOf("Cancelled"));
        var sprint = _db.Sprints.AsNoTracking().Single(s => s.Id == _active);
        Assert.Equal(SprintStatusConstants.Completed, sprint.SprintStatusId);
        Assert.True(sprint.IsCompleted);
        Assert.NotNull(sprint.CompletedDate);
    }

    [Fact]
    public async Task Complete_ToPlanningSprint_MovesUnfinishedThere()
    {
        await _service.CompleteAsync(_active, _planning);
        Assert.Equal(_planning, SprintOf("In Progress"));
    }

    [Fact]
    public async Task Complete_RejectsTargetThatIsNotPlanning()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.CompleteAsync(_active, _active));
    }

    [Fact]
    public async Task Start_RejectsSecondActiveSprint()
    {
        await Assert.ThrowsAsync<ValidationException>(() => _service.StartAsync(_planning));
    }

    [Fact]
    public async Task Start_WorksOnceTheActiveSprintIsCompleted()
    {
        await _service.CompleteAsync(_active, null);
        await _service.StartAsync(_planning);
        Assert.Equal(SprintStatusConstants.Active, _db.Sprints.AsNoTracking().Single(s => s.Id == _planning).SprintStatusId);
    }

    [Fact]
    public async Task UpdateTaskStatus_SavesAndLogsOnlyRealChanges()
    {
        var activity = new Mock<ITaskActivityService>();
        var service = new SprintService(_db, null!, Mock.Of<ICurrentUserServices>(), new TaskService(_db, Mock.Of<ICurrentUserServices>(), activity.Object, Mock.Of<INotificationService>()));
        var taskId = _taskIds["In Progress"];
        var completedId = _db.EmployeeTaskStatus.Single(s => s.Name == "Completed").Id;
        var inProgressId = _db.EmployeeTaskStatus.Single(s => s.Name == "In Progress").Id;

        var unchanged = await service.UpdateTaskStatusAsync(new() { TaskId = taskId, SprintId = _active, StatusId = inProgressId });
        var changed = await service.UpdateTaskStatusAsync(new() { TaskId = taskId, SprintId = _active, StatusId = completedId });

        Assert.True(unchanged.Success);
        Assert.True(changed.Success);
        Assert.Equal(2, changed.CompletedTasks); // the seeded Completed task + this one
        Assert.Equal(completedId, _db.EmployeeTasks.AsNoTracking().Single(t => t.Id == taskId).EmployeeTaskStatusId);
        activity.Verify(a => a.AddActivityAsync(taskId, It.IsAny<int>(), TaskActivityTypes.StatusChanged,
            "Status changed from 'In Progress' to 'Completed'."), Times.Once);
    }

    [Fact]
    public async Task Details_TotalsPointsAndRemainingHours()
    {
        void Set(string title, int points, decimal hours)
        {
            var t = _db.EmployeeTasks.Single(x => x.Id == _taskIds[title]);
            t.StoryPoints = points;
            t.RemainingHours = hours;
        }
        Set("In Progress", 3, 5);
        Set("Completed", 2, 1);
        Set("Cancelled", 1, 2);
        _db.SaveChanges();

        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var details = await new SprintService(_db, mapper, Mock.Of<ICurrentUserServices>(), null!).GetDetailsAsync(_active);

        Assert.Equal(6, details!.TotalStoryPoints);
        Assert.Equal(2, details.CompletedStoryPoints);
        Assert.Equal(5, details.RemainingHours); // only the open task; completed and cancelled don't count
        Assert.Equal(3, details.Tasks.Single(t => t.Id == _taskIds["In Progress"]).StoryPoints);
    }

    [Fact]
    public async Task Details_CapacityPerMember()
    {
        var emp = _db.Employees.First();
        _db.ProjectMembers.Add(new ProjectMember
        {
            CompanyId = emp.CompanyId, ProjectId = _db.Projects.First().Id, EmployeeId = emp.Id,
            ProjectRoleId = _db.ProjectRoles.First().Id, DailyCapacityHours = 6, IsActive = true
        });
        var open = _db.EmployeeTasks.Single(x => x.Id == _taskIds["In Progress"]);
        open.AssignedToEmployeeId = emp.Id;
        open.RemainingHours = 5;
        _db.SaveChanges();

        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var details = (await new SprintService(_db, mapper, Mock.Of<ICurrentUserServices>(), null!).GetDetailsAsync(_active))!;

        Assert.InRange(details.WorkingDaysLeft, 10, 11); // 15 calendar days from today, weekends excluded
        var row = Assert.Single(details.Capacity);
        Assert.Equal(6 * details.WorkingDaysLeft, row.CapacityHours);
        Assert.Equal(5, row.AssignedHours);
    }


    [Fact]
    public async Task Details_LeaveIsTakenOutOfCapacity()
    {
        var emp = _db.Employees.First();
        _db.ProjectMembers.Add(new ProjectMember
        {
            CompanyId = emp.CompanyId, ProjectId = _db.Projects.First().Id, EmployeeId = emp.Id,
            ProjectRoleId = _db.ProjectRoles.First().Id, DailyCapacityHours = 6, IsActive = true
        });
        _db.SaveChanges();
        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var service = new SprintService(_db, mapper, Mock.Of<ICurrentUserServices>(), null!);
        var before = (await service.GetDetailsAsync(_active))!;

        // Away for the whole rest of the sprint: no capacity left, every working day counted as leave.
        _db.Leaves.Add(new Leave { CompanyId = emp.CompanyId, EmployeeId = emp.Id, FromDate = DateTime.Today.AddDays(-30), ToDate = DateTime.Today.AddDays(60) });
        _db.SaveChanges();
        var row = Assert.Single((await service.GetDetailsAsync(_active))!.Capacity);

        Assert.Equal(6 * before.WorkingDaysLeft, before.Capacity.Single().CapacityHours);
        Assert.Equal(0, row.CapacityHours);
        Assert.Equal(before.WorkingDaysLeft, row.LeaveDays);
    }

    [Fact]
    public void Leave_CoversFromAndToDays()
    {
        var leave = new Leave { FromDate = new DateTime(2026, 10, 20), ToDate = new DateTime(2026, 10, 22) };
        Assert.True(leave.Covers(new DateTime(2026, 10, 20, 15, 0, 0)));
        Assert.True(leave.Covers(new DateTime(2026, 10, 22)));
        Assert.False(leave.Covers(new DateTime(2026, 10, 23)));
    }

    [Fact]
    public void SavedFilter_KeepsOnlyFilledFieldsAndNoPage()
    {
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery("?searchText=&statusId=2&label=bug%20fix&page=3&blocked=true");
        Assert.Equal("statusId=2&label=bug%20fix&blocked=true", SavedFilter.Clean(query));
        Assert.Equal("", SavedFilter.Clean(Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery("?searchText=&page=2")));
    }

    [Fact]
    public async Task Details_WorkingDaysFollowTheCompanysWeekend()
    {
        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var service = new SprintService(_db, mapper, Mock.Of<ICurrentUserServices>(), null!);

        int satSun = (await service.GetDetailsAsync(_active))!.WorkingDaysLeft;   // default weekend
        _db.Companies.First().WeekendDays = "Saturday";
        _db.SaveChanges();
        int satOnly = (await service.GetDetailsAsync(_active))!.WorkingDaysLeft;

        // 15 calendar days contain 2 Sundays (or 3), which become working days.
        Assert.InRange(satOnly - satSun, 2, 3);
    }

    [Fact]
    public async Task MoveBacklogTask_SwapsWithNeighbourAndRenumbers()
    {
        var any = _db.EmployeeTasks.First();
        var ids = new List<int>();
        for (int n = 0; n < 3; n++) // backlog shows newest first: B2, B1, B0
        {
            var t = new EmployeeTask
            {
                CompanyId = any.CompanyId, ProjectId = any.ProjectId, Title = "B" + n, Description = "",
                CreatedByEmployeeId = any.CreatedByEmployeeId, EmployeeTaskStatusId = any.EmployeeTaskStatusId,
                EmployeeTaskPriorityId = any.EmployeeTaskPriorityId, CreatedDate = DateTime.UtcNow.AddMinutes(n)
            };
            _db.EmployeeTasks.Add(t);
            _db.SaveChanges();
            ids.Add(t.Id);
        }

        var projects = new ProjectService(_db, null!, null!, null!);
        await projects.MoveBacklogTaskAsync(ids[0], up: true); // B0 moves above B1

        var order = _db.EmployeeTasks.AsNoTracking().Where(x => x.SprintId == null)
            .OrderBy(x => x.BacklogOrder).Select(x => x.Title).ToArray();
        Assert.Equal(new[] { "B2", "B0", "B1" }, order);
    }

    [Fact]
    public async Task Details_BurndownCountsWorkNotDoneByEachDay()
    {
        var sprint = _db.Sprints.Single(s => s.Id == _active);
        // The burndown counts days in the company's time zone, so start from the company's today (not UTC's),
        // or the test fails in the hours when the two dates differ.
        var companyToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Company.FindTimeZone(_db.Companies.First().TimeZoneId)).Date;
        sprint.StartDate = companyToday.AddDays(-2);
        _db.EmployeeTasks.Single(x => x.Id == _taskIds["Completed"]).CompletedDate = sprint.StartDate.AddDays(1);
        _db.SaveChanges();

        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var details = (await new SprintService(_db, mapper, Mock.Of<ICurrentUserServices>(), null!).GetDetailsAsync(_active))!;

        // No story points set, so it counts tasks; the cancelled task is out of scope.
        Assert.Equal("tasks", details.BurndownUnit);
        Assert.Equal(2, details.BurndownTotal);
        Assert.Equal(new decimal[] { 2, 1, 1 }, details.Burndown);
    }

    [Fact]
    public async Task ProjectDetails_VelocityIsCompletedPointsPerFinishedSprint()
    {
        var done = _db.EmployeeTasks.Single(x => x.Id == _taskIds["Completed"]);
        done.StoryPoints = 5;
        _db.EmployeeTasks.Single(x => x.Id == _taskIds["In Progress"]).StoryPoints = 3; // unfinished: not counted
        _db.SaveChanges();
        await _service.CompleteAsync(_active, null);

        var mapper = new AutoMapper.MapperConfiguration(c => c.AddProfile<TaskFlow.Mapping.MappingProfile>()).CreateMapper();
        var details = await new ProjectService(_db, mapper, null!, null!).GetProjectDetailsAsync(done.ProjectId!.Value);

        var v = Assert.Single(details.Velocity);
        Assert.Equal("S1", v.Key);
        Assert.Equal(5, v.Value);
    }

    [Fact]
    public async Task UpdateTaskStatus_PushesLiveUpdateToCompany_OnlyOnRealChange()
    {
        var proxy = new Mock<Microsoft.AspNetCore.SignalR.IClientProxy>();
        var hub = new Mock<Microsoft.AspNetCore.SignalR.IHubContext<LiveHub>>();
        string? group = null;
        hub.Setup(h => h.Clients.Group(It.IsAny<string>())).Callback<string>(g => group = g).Returns(proxy.Object);
        var service = new SprintService(_db, null!, Mock.Of<ICurrentUserServices>(), new TaskService(_db, Mock.Of<ICurrentUserServices>(), Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>()), hub.Object);
        var taskId = _taskIds["In Progress"];
        var inProgress = _db.EmployeeTaskStatus.Single(s => s.Name == "In Progress").Id;
        var completed = _db.EmployeeTaskStatus.Single(s => s.Name == "Completed").Id;

        await service.UpdateTaskStatusAsync(new() { TaskId = taskId, SprintId = _active, StatusId = inProgress }); // no change
        await service.UpdateTaskStatusAsync(new() { TaskId = taskId, SprintId = _active, StatusId = completed });

        proxy.Verify(p => p.SendCoreAsync("taskStatus", It.IsAny<object?[]>(), default), Times.Once);
        Assert.Equal(LiveHub.CompanyGroup(_db.Companies.First().Id), group);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }
}
