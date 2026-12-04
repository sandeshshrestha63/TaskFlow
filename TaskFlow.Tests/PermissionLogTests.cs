using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using TaskFlow.Constants;
using TaskFlow.Controllers;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using Xunit;

public class PermissionLogTests
{
    // Exposes BaseController's protected permission helpers.
    private class Probe : BaseController
    {
        public Probe(ICurrentUserServices user, AppDbContext db) : base(user, db) { }
        public Task Save(int companyId, IEnumerable<string> codes) => SavePermissionsAsync(companyId, Roles.CompanyAdmin, codes);
        public Task<List<PermissionChangeLog>> History(int companyId) => GetPermissionHistoryAsync(companyId);
    }

    [Fact]
    public async Task SavingPermissions_LogsWhoChangedWhat_OnlyWhenSomethingChanged()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var company = new Company { Name = "A" };
        db.Companies.Add(company);
        db.SaveChanges();

        var probe = new Probe(Mock.Of<ICurrentUserServices>(u => u.FullName == "Super Admin"), db);
        await probe.Save(company.Id, new[] { Permissions.TasksView, Permissions.SprintsView });
        await probe.Save(company.Id, new[] { Permissions.TasksView, Permissions.SprintsView }); // no change: no entry
        await probe.Save(company.Id, new[] { Permissions.TasksView });

        var history = await probe.History(company.Id);
        Assert.Equal(2, history.Count);
        Assert.All(history, h => Assert.Equal("Super Admin", h.ChangedBy));
        Assert.Contains(history, h => h.Change == "removed " + Permissions.All[Permissions.SprintsView]);
    }
}
