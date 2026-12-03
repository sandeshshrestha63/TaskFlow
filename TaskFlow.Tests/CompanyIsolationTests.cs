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

    [Fact]
    public void SuperAdmin_SeesAllCompanies()
    {
        using var db = Context(User(0, superAdmin: true));
        Assert.Equal(2, db.EmployeeTaskStatus.Count());
    }

    public void Dispose() => _conn.Dispose();
}
