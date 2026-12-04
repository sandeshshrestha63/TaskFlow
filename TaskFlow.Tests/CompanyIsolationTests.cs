using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using Xunit;

public class CompanyIsolationTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private int _companyA, _companyB;

    public CompanyIsolationTests()
    {
        _conn.Open();
        using var db = Context(null); // no user: filter off, like startup seeding
        db.Database.EnsureCreated();
        var a = new Company { Name = "A" };
        var b = new Company { Name = "B" };
        db.Companies.AddRange(a, b);
        db.SaveChanges();
        (_companyA, _companyB) = (a.Id, b.Id);
        db.EmployeeTaskStatus.AddRange(
            new EmployeeTaskStatus { CompanyId = _companyA, Name = "A-status" },
            new EmployeeTaskStatus { CompanyId = _companyB, Name = "B-status" });
        db.SaveChanges();
    }

    private AppDbContext Context(ICurrentUserServices? user) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, user);

    private static ICurrentUserServices User(int companyId, bool superAdmin = false)
    {
        var u = new Mock<ICurrentUserServices>();
        u.SetupGet(x => x.IsAuthenticated).Returns(true);
        u.SetupGet(x => x.CompanyId).Returns(companyId);
        u.SetupGet(x => x.IsSuperAdmin).Returns(superAdmin);
        u.Setup(x => x.IsInRole(Roles.SuperAdmin)).Returns(superAdmin);
        return u.Object;
    }

    [Fact]
    public void CompanyUser_SeesOnlyOwnCompany()
    {
        using var db = Context(User(_companyA));
        Assert.Equal(new[] { "A-status" }, db.EmployeeTaskStatus.Select(s => s.Name).ToArray());
    }

    [Fact]
    public void CompanyUser_CannotLoadOtherCompanyRowById()
    {
        int bId;
        using (var all = Context(null)) bId = all.EmployeeTaskStatus.Single(s => s.CompanyId == _companyB).Id;

        using var db = Context(User(_companyA));
        Assert.Null(db.EmployeeTaskStatus.Find(bId));
    }

    [Fact]
    public void CompanyUser_CannotSaveRowForOtherCompany()
    {
        using var db = Context(User(_companyA));
        db.EmployeeTaskStatus.Add(new EmployeeTaskStatus { CompanyId = _companyB, Name = "sneaky" });
        Assert.Throws<UnauthorizedAccessException>(() => db.SaveChanges());
    }

    // Task with A's creator/priority; status id chosen per test.
    private EmployeeTask TaskForA(AppDbContext all, int statusCompanyId)
    {
        var emp = new Employee { CompanyId = _companyA, FirstName = "a", LastName = "a", Email = "a@a" };
        var pri = new EmployeeTaskPriority { CompanyId = _companyA, Name = "p" };
        all.AddRange(emp, pri);
        all.SaveChanges();
        return new EmployeeTask
        {
            CompanyId = _companyA, Title = "t", Description = "d",
            CreatedByEmployeeId = emp.Id, EmployeeTaskPriorityId = pri.Id,
            EmployeeTaskStatusId = all.EmployeeTaskStatus.Single(s => s.CompanyId == statusCompanyId).Id
        };
    }

    [Fact]
    public void CompanyUser_CannotReferenceOtherCompanyRow()
    {
        EmployeeTask task;
        using (var all = Context(null)) task = TaskForA(all, _companyB);

        using var db = Context(User(_companyA));
        db.EmployeeTasks.Add(task);
        Assert.Throws<UnauthorizedAccessException>(() => db.SaveChanges());
    }

    [Fact]
    public void CompanyUser_CanReferenceOwnCompanyRows()
    {
        EmployeeTask task;
        using (var all = Context(null)) task = TaskForA(all, _companyA);

        using var db = Context(User(_companyA));
        db.EmployeeTasks.Add(task);
        db.SaveChanges();
        Assert.Equal(1, db.EmployeeTasks.Count());
    }

    // Guards future tables: anything with a CompanyId must be filtered by company (Identity users are filtered in code).
    [Fact]
    public void EveryCompanyTable_HasCompanyFilter()
    {
        using var db = Context(null);
        var unfiltered = db.Model.GetEntityTypes()
            .Where(t => t.FindProperty("CompanyId") != null && t.ClrType != typeof(ApplicationUser))
            .Where(t => t.GetQueryFilter() == null)
            .Select(t => t.ClrType.Name)
            .ToList();
        Assert.Empty(unfiltered);
    }

    [Fact]
    public void CompanyUser_CannotSeeOtherCompanysPermissionsOrEmployees()
    {
        using (var all = Context(null))
        {
            all.RolePermissions.Add(new RolePermission { CompanyId = _companyA, Role = Roles.CompanyAdmin, Permission = Permissions.TasksView });
            all.Employees.Add(new Employee { CompanyId = _companyA, FirstName = "a", LastName = "a", Email = "a@a" });
            all.SaveChanges();
        }

        using var db = Context(User(_companyB));
        Assert.Empty(db.RolePermissions);
        Assert.Empty(db.Employees);
    }

    [Fact]
    public void ProjectRoles_BuiltInSharedCustomPrivate_BuiltInReadOnly()
    {
        using (var all = Context(null))
        {
            all.ProjectRoles.AddRange(
                new ProjectRole { Name = "Developer" },                          // built-in
                new ProjectRole { Name = "A-only role", CompanyId = _companyA }); // company A's own
            all.SaveChanges();
        }

        using var b = Context(User(_companyB));
        Assert.Equal(new[] { "Developer" }, b.ProjectRoles.Select(r => r.Name).ToArray());

        using var a = Context(User(_companyA));
        Assert.Equal(2, a.ProjectRoles.Count());
        a.ProjectRoles.Single(r => r.Name == "Developer").Description = "changed";
        Assert.Throws<UnauthorizedAccessException>(() => a.SaveChanges());
    }

    private static ICurrentUserServices ViewingAs(int companyId)
    {
        var u = new Mock<ICurrentUserServices>();
        u.SetupGet(x => x.IsAuthenticated).Returns(true);
        u.SetupGet(x => x.IsSuperAdmin).Returns(true);
        u.SetupGet(x => x.IsViewingAsCompany).Returns(true);
        u.SetupGet(x => x.CompanyId).Returns(companyId);
        return u.Object;
    }

    [Fact]
    public void SuperAdminViewingAs_SeesOnlyThatCompany()
    {
        using var db = Context(ViewingAs(_companyA));
        Assert.Equal(new[] { "A-status" }, db.EmployeeTaskStatus.Select(s => s.Name).ToArray());
    }

    [Fact]
    public void SuperAdminViewingAs_CannotWriteEvenToThatCompany()
    {
        using var db = Context(ViewingAs(_companyA));
        db.EmployeeTaskStatus.Single().Name = "changed";
        Assert.Throws<UnauthorizedAccessException>(() => db.SaveChanges());
    }

    [Fact]
    public void SuperAdmin_SeesAllCompanies()
    {
        using var db = Context(User(0, superAdmin: true));
        Assert.Equal(2, db.EmployeeTaskStatus.Count());
    }

    public void Dispose() => _conn.Dispose();
}
