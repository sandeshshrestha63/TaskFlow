using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Data;
using TaskFlow.Models;
using TaskFlow.Services;
using Xunit;

public class EmployeeEmailTests
{
    // The email is the login too: changing it must move the login with it, and never onto someone else's address.
    [Fact]
    public async Task ChangingEmail_UpdatesLogin_AndRefusesTakenAddress()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<EmployeeService>();
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        var company = new Company { Name = "A" };
        db.Companies.Add(company);
        db.SaveChanges();

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var login = new ApplicationUser { UserName = "old@a.com", Email = "old@a.com", CompanyId = company.Id };
        await users.CreateAsync(login);
        await users.CreateAsync(new ApplicationUser { UserName = "taken@a.com", Email = "taken@a.com", CompanyId = company.Id });
        var employee = new Employee { FirstName = "Ann", LastName = "Lee", Email = "old@a.com", CompanyId = company.Id, ApplicationUserId = login.Id };
        db.Employees.Add(employee);
        db.SaveChanges();

        var service = scope.ServiceProvider.GetRequiredService<EmployeeService>();

        Assert.Equal("Another account already uses this email.", await service.UpdateEmployee(employee.Id, "Ann", "Lee", "taken@a.com"));
        Assert.Equal("old@a.com", (await users.FindByIdAsync(login.Id))!.Email);

        Assert.Null(await service.UpdateEmployee(employee.Id, "Ann", "Smith", " new@a.com "));
        var moved = await users.FindByIdAsync(login.Id);
        Assert.Equal("new@a.com", moved!.Email);
        Assert.Equal("new@a.com", moved.UserName);
        Assert.Equal("new@a.com", db.Employees.AsNoTracking().Single(e => e.Id == employee.Id).Email);
        Assert.Equal("Smith", db.Employees.AsNoTracking().Single(e => e.Id == employee.Id).LastName);
    }
}

public class OwnProfileTests
{
    // Self-service: a new email needs the token sent to that address; the name change reaches the login (sidebar) too.
    [Fact]
    public async Task OwnEmailChange_NeedsTheEmailedToken_AndOwnNameUpdatesBoth()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<AppDbContext>().AddDefaultTokenProviders();
        services.AddDataProtection();
        services.AddScoped<EmployeeService>();
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        var company = new Company { Name = "A" };
        db.Companies.Add(company);
        db.SaveChanges();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var me = new ApplicationUser { UserName = "me@a.com", Email = "me@a.com", CompanyId = company.Id };
        await users.CreateAsync(me);
        db.Employees.Add(new Employee { FirstName = "Old", LastName = "Name", Email = "me@a.com", CompanyId = company.Id, ApplicationUserId = me.Id });
        db.SaveChanges();
        var service = scope.ServiceProvider.GetRequiredService<EmployeeService>();

        await service.UpdateOwnNameAsync(me, "New", "Person");
        Assert.Equal("New Person", (await users.FindByIdAsync(me.Id))!.FullName);
        Assert.Equal("New", db.Employees.AsNoTracking().Single().FirstName);

        // A token made for one address can't switch the account to another.
        var token = await users.GenerateChangeEmailTokenAsync(me, "mine@a.com");
        Assert.NotNull(await service.ConfirmEmailChangeAsync(me, "someone-else@a.com", token));
        Assert.Equal("me@a.com", (await users.FindByIdAsync(me.Id))!.Email);

        Assert.Null(await service.ConfirmEmailChangeAsync(me, "mine@a.com", token));
        var after = (await users.FindByIdAsync(me.Id))!;
        Assert.Equal(("mine@a.com", "mine@a.com", true), (after.Email, after.UserName, after.EmailConfirmed));
        Assert.Equal("mine@a.com", db.Employees.AsNoTracking().Single().Email);
    }
}
