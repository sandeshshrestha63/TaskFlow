using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.DTOs.Notification;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using TaskFlow.ViewModels;
using TaskFlow.ViewModels.EmployeeTask;
using Xunit;

public class TaskServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private int _companyA, _creatorA, _workerA, _priorityA, _pendingA, _completedA, _taskA;
    private int _workerB, _priorityB, _completedB;

    public TaskServiceTests()
    {
        _conn.Open();
        using var db = Context(null); // no user: filter off, like seeding
        db.Database.EnsureCreated();
        var a = new Company { Name = "A" };
        var b = new Company { Name = "B" };
        db.Companies.AddRange(a, b);
        db.SaveChanges();
        _companyA = a.Id;

        Employee Person(int company, string name) => new() { CompanyId = company, FirstName = name, LastName = "X", Email = name + "@x" };
        var creatorA = Person(a.Id, "creator"); var workerA = Person(a.Id, "worker"); var workerB = Person(b.Id, "other");
        db.Employees.AddRange(creatorA, workerA, workerB);
        var priorityA = new EmployeeTaskPriority { CompanyId = a.Id, Name = "Normal", IsActive = true };
        var priorityB = new EmployeeTaskPriority { CompanyId = b.Id, Name = "Normal", IsActive = true };
        db.TaskPriorities.AddRange(priorityA, priorityB);
        var pendingA = new EmployeeTaskStatus { CompanyId = a.Id, Name = "Pending", IsActive = true, IsDefault = true };
        var completedA = new EmployeeTaskStatus { CompanyId = a.Id, Name = TaskStatusNames.Completed, IsActive = true };
        var completedB = new EmployeeTaskStatus { CompanyId = b.Id, Name = TaskStatusNames.Completed, IsActive = true };
        db.EmployeeTaskStatus.AddRange(pendingA, completedA, completedB);
        db.SaveChanges();

        var task = new EmployeeTask
        {
            CompanyId = a.Id, Title = "Ship it", Description = "", CreatedByEmployeeId = creatorA.Id, AssignedToEmployeeId = workerA.Id,
            EmployeeTaskStatusId = pendingA.Id, EmployeeTaskPriorityId = priorityA.Id
        };
        db.EmployeeTasks.Add(task);
        db.SaveChanges();

        (_creatorA, _workerA, _priorityA, _pendingA, _completedA, _taskA) = (creatorA.Id, workerA.Id, priorityA.Id, pendingA.Id, completedA.Id, task.Id);
        (_workerB, _priorityB, _completedB) = (workerB.Id, priorityB.Id, completedB.Id);
    }

    private AppDbContext Context(ICurrentUserServices? user) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, user);

    private ICurrentUserServices UserA(int employeeId) => Mock.Of<ICurrentUserServices>(u =>
        u.IsAuthenticated && u.CompanyId == _companyA && u.EmployeeId == employeeId && u.TimeZone == TimeZoneInfo.Utc);

    [Fact]
    public async Task Create_RefusesPeopleAndPrioritiesFromAnotherCompany()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        EmployeeTaskDataVM Form(int assignee, int priority) => new() { Title = "New", Description = "", AssignedToEmployeeId = assignee, EmployeeTaskPriorityId = priority };

        Assert.NotNull(await service.CreateAsync(Form(_workerB, _priorityA)));
        Assert.NotNull(await service.CreateAsync(Form(_workerA, _priorityB)));
        Assert.Null(await service.CreateAsync(Form(_workerA, _priorityA)));

        var created = db.EmployeeTasks.AsNoTracking().Single(t => t.Title == "New");
        Assert.Equal(_pendingA, created.EmployeeTaskStatusId); // the company's default status
        Assert.Equal(_companyA, created.CompanyId);
    }

    [Fact]
    public async Task Create_SavesCustomFieldsAndRefusesBadValues()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        db.Companies.Single(c => c.Id == _companyA).TaskFields = System.Text.Json.JsonSerializer.Serialize(new List<TaskField>
            { new(1, "Client", "Text", null), new(2, "Cost", "Number", null), new(3, "Platform", "Choice", "Web, Mobile") });
        db.SaveChanges();
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        EmployeeTaskDataVM Form(string title, string cost, string platform) => new()
        {
            Title = title, Description = "", AssignedToEmployeeId = _workerA, EmployeeTaskPriorityId = _priorityA,
            Fields = new() { ["1"] = " Acme ", ["2"] = cost, ["3"] = platform, ["99"] = "not a field" }
        };

        Assert.Equal("Cost must be a number.", await service.CreateAsync(Form("Bad", "lots", "Web")));
        Assert.Equal("Pick one of the choices for Platform.", await service.CreateAsync(Form("Bad", "5", "Desktop")));
        Assert.Null(await service.CreateAsync(Form("Good", "1500.50", "mobile")));

        var saved = TaskField.ParseValues(db.EmployeeTasks.AsNoTracking().Single(t => t.Title == "Good").FieldValues);
        Assert.Equal(new Dictionary<string, string> { ["1"] = "Acme", ["2"] = "1500.50", ["3"] = "Mobile" }, saved);
        Assert.False(db.EmployeeTasks.Any(t => t.Title == "Bad"));
    }

    [Fact]
    public void TaskField_ChecksDatesAndDescribesValues()
    {
        var date = new TaskField(1, "Go-live", "Date", null);
        Assert.Equal(("2026-12-24", (string?)null), date.Check("2026-12-24"));
        Assert.Equal("Go-live must be a date.", date.Check("24/12/2026").Error);
        Assert.Equal((null, null), date.Check("  "));
        Assert.Equal("Go-live: 2026-12-24", TaskField.Describe(new() { date }, "{\"1\":\"2026-12-24\",\"7\":\"removed field\"}"));
    }

    [Fact]
    public async Task ChangeStatus_TracksCompletion_TellsTheCreator_AndRefusesOtherCompanyStatus()
    {
        var user = UserA(_workerA);
        using var db = Context(user);
        var notifications = new Mock<INotificationService>();
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), notifications.Object);

        Assert.Equal(("Status not found.", false), await service.ChangeStatusAsync(_taskA, _completedB));

        Assert.Equal((null, true), await service.ChangeStatusAsync(_taskA, _completedA));
        Assert.NotNull(db.EmployeeTasks.AsNoTracking().Single(t => t.Id == _taskA).CompletedDate);
        notifications.Verify(n => n.CreateNotificationAsync(It.Is<NotificationRequest>(r => r.NotificationType == NotificationType.TaskCompleted),
            It.Is<IEnumerable<int>>(ids => ids.Single() == _creatorA)), Times.Once);

        Assert.Equal((null, false), await service.ChangeStatusAsync(_taskA, _completedA)); // no change, no second notice

        Assert.Equal((null, true), await service.ChangeStatusAsync(_taskA, _pendingA)); // reopened
        Assert.Null(db.EmployeeTasks.AsNoTracking().Single(t => t.Id == _taskA).CompletedDate);
    }

    [Fact]
    public async Task Update_RefusesMakingATaskItsOwnParent()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());

        var error = await service.UpdateAsync(new EmployeeTaskDataVM
        {
            Id = _taskA, Title = "Ship it", Description = "", AssignedToEmployeeId = _workerA, EmployeeTaskPriorityId = _priorityA, ParentTaskId = _taskA
        });
        Assert.Contains("under itself", error);
    }

    [Fact]
    public async Task Hierarchy_ParentMustBeABiggerKind_AndOldItemsStayEditable()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        EmployeeTaskDataVM Form(string title, WorkItemType type, int? parent = null, long id = 0) => new()
        {
            Id = id, Title = title, Description = "", AssignedToEmployeeId = _workerA, EmployeeTaskPriorityId = _priorityA, WorkItemType = type, ParentTaskId = parent
        };
        int IdOf(string title) => db.EmployeeTasks.AsNoTracking().Single(t => t.Title == title).Id;

        Assert.Null(await service.CreateAsync(Form("Epic", WorkItemType.Epic)));
        Assert.Null(await service.CreateAsync(Form("Feature", WorkItemType.Feature, IdOf("Epic"))));
        Assert.Null(await service.CreateAsync(Form("Bug", WorkItemType.Bug, IdOf("Feature"))));
        Assert.Contains("can't go under", await service.CreateAsync(Form("Epic under bug", WorkItemType.Epic, IdOf("Bug"))));
        Assert.Contains("can't go under", await service.CreateAsync(Form("Task under task", WorkItemType.Task, _taskA)));

        // The Epic has a Feature under it, so it can't become a Story.
        Assert.Contains("sub-items", await service.UpdateAsync(Form("Epic", WorkItemType.Story, id: IdOf("Epic"))));

        // A Task under a Task saved before these rules: editing its title (same parent, same type) still works.
        db.EmployeeTasks.Single(t => t.Id == _taskA).ParentTaskId = null;
        var old = new EmployeeTask { CompanyId = _companyA, Title = "Old child", Description = "", CreatedByEmployeeId = _creatorA,
            AssignedToEmployeeId = _workerA, EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA, ParentTaskId = _taskA };
        db.EmployeeTasks.Add(old);
        db.SaveChanges();
        Assert.Null(await service.UpdateAsync(Form("Old child renamed", WorkItemType.Task, _taskA, old.Id)));
    }

    [Fact]
    public async Task Rollup_CountsEveryLevelUnderneath()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        EmployeeTask Item(string title, WorkItemType type, int? parent, bool done) => new()
        {
            CompanyId = _companyA, Title = title, Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _workerA,
            EmployeeTaskStatusId = done ? _completedA : _pendingA, EmployeeTaskPriorityId = _priorityA, WorkItemType = type, ParentTaskId = parent
        };
        var epic = Item("Epic", WorkItemType.Epic, null, false); db.EmployeeTasks.Add(epic); db.SaveChanges();
        var feature = Item("Feature", WorkItemType.Feature, epic.Id, false); db.EmployeeTasks.Add(feature); db.SaveChanges();
        var story = Item("Story", WorkItemType.Story, feature.Id, false);
        db.EmployeeTasks.AddRange(story, Item("Bug", WorkItemType.Bug, feature.Id, true)); db.SaveChanges();
        db.EmployeeTasks.Add(Item("Task", WorkItemType.Task, story.Id, true)); db.SaveChanges();

        Assert.Equal((2, 4), await service.RollupAsync(epic.Id));   // Feature, Story, Bug (done), Task (done)
        Assert.Equal((1, 1), await service.RollupAsync(story.Id));
    }

    [Theory]
    [InlineData(" Frontend,  urgent ,URGENT,, Client   A ", ",frontend,urgent,client a,")]
    [InlineData(" , ", null)]
    [InlineData(null, null)]
    public void Labels_AreTidied(string? input, string? stored) => Assert.Equal(stored, EmployeeTask.NormalizeLabels(input));

    // Steps are addressed by position plus the text the page showed, so a list someone else changed isn't ticked wrongly.
    [Fact]
    public async Task Checklist_AddToggleRemove_AndRefusesAStaleStep()
    {
        var user = UserA(_workerA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        List<ChecklistItem> Steps() => ChecklistItem.Parse(db.EmployeeTasks.AsNoTracking().Single(t => t.Id == _taskA).Checklist);

        Assert.Null(await service.ChecklistAsync(_taskA, "add", -1, "Write tests"));
        Assert.Null(await service.ChecklistAsync(_taskA, "add", -1, "Deploy"));
        Assert.NotNull(await service.ChecklistAsync(_taskA, "add", -1, "  "));
        Assert.Null(await service.ChecklistAsync(_taskA, "toggle", 1, "Deploy"));
        Assert.Equal(new[] { new ChecklistItem("Write tests", false), new ChecklistItem("Deploy", true) }, Steps());

        Assert.NotNull(await service.ChecklistAsync(_taskA, "toggle", 0, "Deploy"));   // step 0 isn't "Deploy" any more
        Assert.Null(await service.ChecklistAsync(_taskA, "remove", 0, "Write tests"));
        Assert.Null(await service.ChecklistAsync(_taskA, "remove", 0, "Deploy"));
        Assert.Null(db.EmployeeTasks.AsNoTracking().Single(t => t.Id == _taskA).Checklist);
    }

    [Fact]
    public async Task Blockers_RefuseLoops_AndCompletingTheLastBlockerTellsTheAssignee()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var notifications = new Mock<INotificationService>();
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), notifications.Object);
        EmployeeTask Item(string title) => new()
        {
            CompanyId = _companyA, Title = title, Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _workerA,
            EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA
        };
        var api = Item("API"); var db1 = Item("Database"); var ui = Item("UI");
        db.EmployeeTasks.AddRange(api, db1, ui);
        db.SaveChanges();

        Assert.Null(await service.AddBlockerAsync(ui.Id, api.Id));     // UI waits on API
        Assert.Null(await service.AddBlockerAsync(api.Id, db1.Id));    // API waits on Database
        Assert.NotNull(await service.AddBlockerAsync(db1.Id, ui.Id));  // Database waiting on UI would be a loop
        Assert.NotNull(await service.AddBlockerAsync(ui.Id, ui.Id));
        Assert.NotNull(await service.AddBlockerAsync(ui.Id, _taskA + 999));

        var waiting = await TaskService.WaitingOnAsync(db, new[] { ui.Id, api.Id, db1.Id });
        Assert.Equal("API (Pending)", waiting[ui.Id]);                  // the 🔒 tooltip text
        Assert.False(waiting.ContainsKey(db1.Id));                     // waits on nothing

        await service.ChangeStatusAsync(db1.Id, _completedA);          // frees API
        Assert.False((await TaskService.WaitingOnAsync(db, new[] { api.Id })).ContainsKey(api.Id));
        notifications.Verify(n => n.CreateNotificationAsync(It.Is<NotificationRequest>(r => r.Title == "Task unblocked" && r.Message.Contains("'API'")),
            It.Is<IEnumerable<int>>(ids => ids.Single() == _workerA)), Times.Once);
        notifications.Verify(n => n.CreateNotificationAsync(It.Is<NotificationRequest>(r => r.Message.Contains("'UI'")), It.IsAny<IEnumerable<int>>()), Times.Never);
    }

    // A watcher gets status and comment updates; nobody is told about their own change; unwatching stops it.
    [Fact]
    public async Task Watchers_GetUpdates_UntilTheyStopWatching()
    {
        int watcherId;
        using (var seed = Context(null))
        {
            var watcher = new Employee { CompanyId = _companyA, FirstName = "watcher", LastName = "X", Email = "watcher@x" };
            seed.Employees.Add(watcher);
            seed.SaveChanges();
            watcherId = watcher.Id;
        }
        var watcherUser = UserA(watcherId);
        using (var db = Context(watcherUser))
            Assert.Null(await new TaskService(db, watcherUser, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>()).ToggleWatchAsync(_taskA));

        var worker = UserA(_workerA);
        using var workerDb = Context(worker);
        var notifications = new Mock<INotificationService>();
        var service = new TaskService(workerDb, worker, Mock.Of<ITaskActivityService>(), notifications.Object);
        await service.ChangeStatusAsync(_taskA, _completedA);
        await service.AddCommentAsync(new TaskCommentVM { TaskId = _taskA, Comment = "done" });
        notifications.Verify(n => n.CreateNotificationAsync(It.Is<NotificationRequest>(r => r.Title == "Task Completed"),
            It.Is<IEnumerable<int>>(ids => ids.Contains(watcherId) && ids.Contains(_creatorA) && !ids.Contains(_workerA))), Times.Once);
        notifications.Verify(n => n.CreateNotificationAsync(It.Is<NotificationRequest>(r => r.Title == "New Comment"),
            It.Is<IEnumerable<int>>(ids => ids.Contains(watcherId))), Times.Once);

        using (var db = Context(watcherUser))
            Assert.Null(await new TaskService(db, watcherUser, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>()).ToggleWatchAsync(_taskA));
        notifications.Invocations.Clear();
        await service.AddCommentAsync(new TaskCommentVM { TaskId = _taskA, Comment = "again" });
        notifications.Verify(n => n.CreateNotificationAsync(It.IsAny<NotificationRequest>(), It.Is<IEnumerable<int>>(ids => ids.Contains(watcherId))), Times.Never);
    }

    // Completing a repeating task creates the next one (fresh checklist, next due date, never already overdue);
    // the repeat moves to the new task, so reopening and completing the old one again creates nothing more.
    [Fact]
    public async Task RepeatingTask_CreatesTheNextOne_Once()
    {
        var today = DateTime.UtcNow.Date;
        var user = Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == _companyA && u.EmployeeId == _creatorA
            && u.TimeZone == TimeZoneInfo.Utc && u.Today == today);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        var weekly = new EmployeeTask
        {
            CompanyId = _companyA, Title = "Weekly report", Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _workerA,
            EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA, Repeat = Repeat.Weekly, Labels = ",reports,",
            DueDate = today.AddDays(-15),   // three weeks behind: the next must not be overdue already
            Checklist = ChecklistItem.Serialize(new() { new("Collect numbers", true) })
        };
        db.EmployeeTasks.Add(weekly);
        db.SaveChanges();

        await service.ChangeStatusAsync(weekly.Id, _completedA);
        var series = db.EmployeeTasks.AsNoTracking().Where(t => t.Title == "Weekly report").OrderBy(t => t.Id).ToList();
        Assert.Equal(2, series.Count);
        var next = series[1];
        Assert.Equal(today.AddDays(6), next.DueDate);                   // -15 +7 +7 +7
        Assert.Equal((Repeat.Weekly, Repeat.None), (next.Repeat, series[0].Repeat));
        Assert.Equal(_pendingA, next.EmployeeTaskStatusId);
        Assert.Equal(",reports,", next.Labels);
        Assert.False(ChecklistItem.Parse(next.Checklist).Single().Done);

        await service.ChangeStatusAsync(weekly.Id, _pendingA);           // reopen the old one
        await service.ChangeStatusAsync(weekly.Id, _completedA);
        Assert.Equal(2, db.EmployeeTasks.Count(t => t.Title == "Weekly report"));
    }

    // A month-end task stays at month end: Jan 31 → Feb 28 → Mar 31 ... (it used to stick to the 28th after February).
    [Fact]
    public async Task MonthlyRepeat_KeepsMonthEnd()
    {
        var today = DateTime.UtcNow.Date;
        var user = Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == _companyA && u.EmployeeId == _creatorA
            && u.TimeZone == TimeZoneInfo.Utc && u.Today == today);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        var invoices = new EmployeeTask
        {
            CompanyId = _companyA, Title = "Month-end invoices", Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _workerA,
            EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA, Repeat = Repeat.Monthly, DueDate = new DateTime(today.Year - 1, 1, 31)
        };
        db.EmployeeTasks.Add(invoices);
        db.SaveChanges();

        await service.ChangeStatusAsync(invoices.Id, _completedA);
        var next = db.EmployeeTasks.AsNoTracking().Single(t => t.Title == "Month-end invoices" && t.Id != invoices.Id);
        Assert.Equal(DateTime.DaysInMonth(next.DueDate!.Value.Year, next.DueDate.Value.Month), next.DueDate.Value.Day);   // a month's last day
        Assert.True(next.DueDate.Value >= today);
    }

    [Fact]
    public async Task Template_SavesATaskTree_AndCreatesItAgainInAProject()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        var project = new Project
        {
            CompanyId = _companyA, Name = "Client X", StartDate = DateTime.UtcNow, CreatedByEmployeeId = _creatorA,
            ProjectStatus = new ProjectStatus { Name = "Active" }, ProjectPriority = new ProjectPriority { Name = "Normal" }
        };
        db.Projects.Add(project);
        EmployeeTask Item(string title, WorkItemType type, EmployeeTask? parent) => new()
        {
            CompanyId = _companyA, Title = title, Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _creatorA,
            EmployeeTaskStatusId = _completedA, EmployeeTaskPriorityId = _priorityA, WorkItemType = type, ParentTask = parent, Labels = ",onboarding,",
            Checklist = ChecklistItem.Serialize(new() { new("Done before", true) })
        };
        var story = Item("Onboarding", WorkItemType.Story, null);
        var kickoff = Item("Kick-off call", WorkItemType.Task, story);
        var access = Item("Give access", WorkItemType.Task, story);
        var vpn = Item("VPN", WorkItemType.Task, access);
        db.EmployeeTasks.AddRange(story, kickoff, access, vpn);
        db.SaveChanges();

        Assert.NotNull(await service.SaveAsTemplateAsync(story.Id, "  "));
        Assert.Null(await service.SaveAsTemplateAsync(story.Id, "New client"));
        var template = db.TaskTemplates.Single();
        Assert.Equal(4, template.ItemList().Count);

        Assert.NotNull((await service.CreateFromTemplateAsync(template.Id, project.Id, _workerB)).Error);   // another company's person
        Assert.Equal((null, 4), await service.CreateFromTemplateAsync(template.Id, project.Id, _workerA));
        var created = db.EmployeeTasks.AsNoTracking().Where(t => t.ProjectId == project.Id).ToList();
        var newStory = created.Single(t => t.Title == "Onboarding");
        var newAccess = created.Single(t => t.Title == "Give access");
        Assert.Null(newStory.ParentTaskId);
        Assert.Equal(newStory.Id, newAccess.ParentTaskId);
        Assert.Equal(newAccess.Id, created.Single(t => t.Title == "VPN").ParentTaskId);   // three levels kept
        Assert.All(created, t =>
        {
            Assert.Equal(_workerA, t.AssignedToEmployeeId);
            Assert.Equal(_pendingA, t.EmployeeTaskStatusId);
            Assert.Equal(",onboarding,", t.Labels);
            Assert.False(ChecklistItem.Parse(t.Checklist).Single().Done);
        });
    }

    [Fact]
    public async Task BulkUpdate_ChangesStatusAssigneeAndLabels_ForEveryTickedTask()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        EmployeeTask Item(string title, string? labels) => new()
        {
            CompanyId = _companyA, Title = title, Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _creatorA,
            EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA, Labels = labels
        };
        var one = Item("One", ",old,"); var two = Item("Two", null); var untouched = Item("Three", ",old,");
        db.EmployeeTasks.AddRange(one, two, untouched);
        db.SaveChanges();

        Assert.NotNull((await service.BulkUpdateAsync(new[] { one.Id }, null, null, null, null)).Error);      // nothing chosen
        Assert.NotNull((await service.BulkUpdateAsync(new[] { one.Id }, null, _workerB, null, null)).Error);  // other company
        Assert.Equal((null, 2), await service.BulkUpdateAsync(new[] { one.Id, two.Id }, _completedA, _workerA, "Urgent", "old"));

        foreach (var t in db.EmployeeTasks.AsNoTracking().Where(t => t.Id == one.Id || t.Id == two.Id).ToList())
        {
            Assert.Equal(_completedA, t.EmployeeTaskStatusId);
            Assert.NotNull(t.CompletedDate);                 // through ChangeStatusAsync
            Assert.Equal(_workerA, t.AssignedToEmployeeId);
            Assert.Equal(",urgent,", t.Labels);
        }
        Assert.Equal(",old,", db.EmployeeTasks.AsNoTracking().Single(t => t.Id == untouched.Id).Labels);
    }

    // A blank description box arrives as null; saving must not fail (the column doesn't allow null).
    [Fact]
    public async Task BlankDescription_SavesOnCreateAndEdit()
    {
        var user = UserA(_creatorA);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        Assert.Null(await service.CreateAsync(new EmployeeTaskDataVM { Title = "No text", Description = null, AssignedToEmployeeId = _workerA, EmployeeTaskPriorityId = _priorityA }));
        var id = db.EmployeeTasks.AsNoTracking().Single(t => t.Title == "No text").Id;
        Assert.Null(await service.UpdateAsync(new EmployeeTaskDataVM { Id = id, Title = "No text", Description = null, AssignedToEmployeeId = _workerA, EmployeeTaskPriorityId = _priorityA }));
        Assert.Equal("", db.EmployeeTasks.AsNoTracking().Single(t => t.Id == id).Description);
    }

    // Stopping logs the time rounded to a quarter hour; under 5 minutes logs nothing; over 12 hours logs nothing;
    // starting on another task first stops (and logs) the running one.
    [Fact]
    public async Task Timer_LogsRoundedTime_AndOnlyOneRunsAtATime()
    {
        var user = Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == _companyA && u.EmployeeId == _workerA
            && u.TimeZone == TimeZoneInfo.Utc && u.Today == DateTime.UtcNow.Date);
        using var db = Context(user);
        var service = new TaskService(db, user, Mock.Of<ITaskActivityService>(), Mock.Of<INotificationService>());
        var other = new EmployeeTask
        {
            CompanyId = _companyA, Title = "Other", Description = "", CreatedByEmployeeId = _creatorA, AssignedToEmployeeId = _workerA,
            EmployeeTaskStatusId = _pendingA, EmployeeTaskPriorityId = _priorityA
        };
        db.EmployeeTasks.Add(other);
        db.SaveChanges();
        var me = db.Employees.Single(e => e.Id == _workerA);
        decimal Actual(int id) => db.EmployeeTasks.AsNoTracking().Single(t => t.Id == id).ActualHours ?? 0;

        Assert.Null(await service.StartTimerAsync(_taskA));
        me.TimerStartedUtc = DateTime.UtcNow.AddMinutes(-80);   // 1h20 → 1.25h
        db.SaveChanges();
        Assert.Null(await service.StartTimerAsync(other.Id));   // switching logs the first one
        Assert.Equal(1.25m, Actual(_taskA));
        Assert.Equal(other.Id, me.TimerTaskId);

        Assert.Equal((null, 0m, other.Id), await service.StopTimerAsync());   // just started: under 5 minutes
        Assert.Equal(0m, Actual(other.Id));
        Assert.Null(me.TimerTaskId);
        Assert.NotNull((await service.StopTimerAsync()).Error);              // nothing running

        await service.StartTimerAsync(other.Id);
        me.TimerStartedUtc = DateTime.UtcNow.AddHours(-13);                  // left running overnight
        db.SaveChanges();
        Assert.NotNull((await service.StopTimerAsync()).Error);
        Assert.Equal(0m, Actual(other.Id));
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31 }, "application/pdf")]                       // %PDF-1
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, "image/gif")]                             // GIF89a
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 }, "image/png")]
    [InlineData(new byte[] { (byte)'<', (byte)'s', (byte)'v', (byte)'g', (byte)'>' }, null)]                  // SVG: download only
    [InlineData(new byte[] { (byte)'<', (byte)'h', (byte)'t', (byte)'m', (byte)'l', (byte)'>' }, null)]
    public void AttachmentPreview_OnlyRealImagesAndPdfs(byte[] head, string? type) =>
        Assert.Equal(type, FileHelper.PreviewContentType(head));

    public void Dispose() => _conn.Dispose();
}

