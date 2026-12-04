using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Data;
using TaskFlow.Identity;
using TaskFlow.Models;
using Xunit;

public class SignInTests
{
    // Every sign-in path (password, two-factor code, Google) asks CanSignInAsync, so this covers them all.
    [Fact]
    public async Task DeactivatedUserOrCompany_CannotSignIn()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAuthentication();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<AppDbContext>().AddSignInManager<AppSignInManager>();
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        var open = new Company { Name = "Open" };
        var closed = new Company { Name = "Closed", IsActive = false };
        db.Companies.AddRange(open, closed);
        db.SaveChanges();

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var active = new ApplicationUser { UserName = "a@x", Email = "a@x", CompanyId = open.Id, IsActive = true };
        var inactive = new ApplicationUser { UserName = "i@x", Email = "i@x", CompanyId = open.Id, IsActive = false };
        var inClosedCompany = new ApplicationUser { UserName = "c@x", Email = "c@x", CompanyId = closed.Id, IsActive = true };
        foreach (var u in new[] { active, inactive, inClosedCompany })
            await users.CreateAsync(u);

        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        Assert.IsType<AppSignInManager>(signIn);
        Assert.True(await signIn.CanSignInAsync(active));
        Assert.False(await signIn.CanSignInAsync(inactive));
        Assert.False(await signIn.CanSignInAsync(inClosedCompany));
    }
}
