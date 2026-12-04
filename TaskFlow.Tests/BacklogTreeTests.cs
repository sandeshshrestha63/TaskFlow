using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Models;
using TaskFlow.SeedData;
using TaskFlow.Services;
using Xunit;

public class BacklogTreeTests
{
    // The backlog reads as a tree (Epic > Feature > Story), and moving an item only swaps it with a sibling.
    [Fact]
    public async Task Backlog_IsATree_AndMovesStayAmongSiblings()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        await InitialSeeder.InitializeAsync(db);

        var company = new Company { Name = "A" };
        db.Companies.Add(company);
        db.SaveChanges();
        var emp = new Employee { CompanyId = company.Id, FirstName = "a", LastName = "a", Email = "a@a" };
        var priority = new EmployeeTaskPriority { CompanyId = company.Id, Name = "p" };
        var status = new EmployeeTaskStatus { CompanyId = company.Id, Name = "Pending", IsActive = true };
        db.AddRange(emp, priority, status);
        db.SaveChanges();
        var project = new Project
        {
            CompanyId = company.Id, Name = "P", CreatedByEmployeeId = emp.Id, CreatedDate = DateTime.UtcNow,
            ProjectStatusId = db.ProjectStatus.First().Id, ProjectPriorityId = db.ProjectPriorities.First().Id
        };
        db.Projects.Add(project);
        db.SaveChanges();

        int order = 0;
        int Add(string title, WorkItemType type, int? parent)
        {
            var t = new EmployeeTask
            {
                CompanyId = company.Id, ProjectId = project.Id, Title = title, Description = "", CreatedByEmployeeId = emp.Id,
                EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id, WorkItemType = type, ParentTaskId = parent,
                BacklogOrder = order++
            };
            db.EmployeeTasks.Add(t);
            db.SaveChanges();
            return t.Id;
        }
        // Added out of tree order on purpose: the loose story comes before the epic.
        var loose = Add("Loose story", WorkItemType.Story, null);
        var epic = Add("Epic", WorkItemType.Epic, null);
        var feature = Add("Feature", WorkItemType.Feature, epic);
        var storyA = Add("Story A", WorkItemType.Story, feature);
        var storyB = Add("Story B", WorkItemType.Story, feature);

        var service = new ProjectService(db, null!, null!, null!);
        async Task<string> Tree() => string.Join(" | ", (await service.GetProjectBacklogAsync(project.Id)).Tasks.Select(t => $"{t.Depth}:{t.Title}"));

        Assert.Equal("0:Loose story | 0:Epic | 1:Feature | 2:Story A | 2:Story B", await Tree());

        await service.MoveBacklogTaskAsync(storyB, up: true);   // swaps with its sibling Story A
        Assert.Equal("0:Loose story | 0:Epic | 1:Feature | 2:Story B | 2:Story A", await Tree());

        await service.MoveBacklogTaskAsync(feature, up: true);  // first under its Epic: nowhere to go
        await service.MoveBacklogTaskAsync(epic, up: true);     // swaps with the other top-level item
        Assert.Equal("0:Epic | 1:Feature | 2:Story B | 2:Story A | 0:Loose story", await Tree());
    }
}
