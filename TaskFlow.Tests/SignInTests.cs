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

public class CompanyAddressTests
{
    [Theory]
    [InlineData("lumbini.localhost", "localhost", "lumbini")]
    [InlineData("LUMBINI.LocalHost", "localhost", "lumbini")]
    [InlineData("localhost", "localhost", null)]              // the main address
    [InlineData("a.b.localhost", "localhost", null)]          // deeper names aren't company addresses
    [InlineData("lumbini.example.com", "localhost", null)]    // another domain
    [InlineData("lumbini.tasks.example.com", "tasks.example.com", "lumbini")]
    public void SubdomainFromHost(string host, string baseDomain, string? expected) =>
        Assert.Equal(expected, Company.SubdomainFromHost(host, baseDomain));

    [Theory]
    [InlineData("lumbini", true)]
    [InlineData("nepal-pos2", true)]
    [InlineData("-bad", false)]
    [InlineData("bad-", false)]
    [InlineData("Upper", false)]
    [InlineData("has.dot", false)]
    [InlineData("www", false)]                                // reserved
    [InlineData("admin", false)]
    public void IsValidSubdomain(string subdomain, bool valid) => Assert.Equal(valid, Company.IsValidSubdomain(subdomain));

    // On a company's address only that company's people can sign in (every sign-in path asks CanSignInAsync).
    [Fact]
    public async Task OnACompanyAddress_OnlyItsOwnPeopleCanSignIn()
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
        var lumbini = new Company { Name = "Lumbini", Subdomain = "lumbini" };
        var other = new Company { Name = "Other" };
        db.Companies.AddRange(lumbini, other);
        db.SaveChanges();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var own = new ApplicationUser { UserName = "own@x", Email = "own@x", CompanyId = lumbini.Id, IsActive = true };
        var outsider = new ApplicationUser { UserName = "out@x", Email = "out@x", CompanyId = other.Id, IsActive = true };
        var superAdmin = new ApplicationUser { UserName = "sa@x", Email = "sa@x", IsActive = true };
        foreach (var u in new[] { own, outsider, superAdmin })
            await users.CreateAsync(u);

        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext = http;
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();

        // Wrong passwords tried on another company's address count towards the lockout, like everywhere else
        // (that sign-in is refused before the password check, so the page has to count them itself).
        await users.SetLockoutEnabledAsync(outsider, true);
        await users.AddPasswordAsync(outsider, "Right-pass-1");
        var loginHttp = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = scope.ServiceProvider };
        loginHttp.Items[Company.HostItemKey] = lumbini;
        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext = loginHttp;
        var login = new TaskFlow.Areas.Identity.Pages.Account.LoginModel(scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>(), users,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TaskFlow.Areas.Identity.Pages.Account.LoginModel>.Instance)
        {
            PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = loginHttp },
            Input = new() { Email = "out@x", Password = "wrong" }
        };
        for (int i = 0; i < 5; i++, login.ModelState.Clear())
            await login.OnPostAsync("/");
        Assert.True(await users.IsLockedOutAsync(outsider));
        login.ModelState.Clear();
        login.Input.Password = "Right-pass-1";                    // even the right password now gets no hint
        await login.OnPostAsync("/");
        Assert.Contains("locked", login.ModelState[string.Empty]!.Errors.Single().ErrorMessage);
        scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext = http;   // back to the main address

        // Main address: everyone (active) can sign in.
        Assert.True(await signIn.CanSignInAsync(outsider));

        // lumbini's address (Program.cs puts the company in Items): only lumbini's people.
        http.Items[Company.HostItemKey] = lumbini;
        Assert.True(await signIn.CanSignInAsync(own));
        Assert.False(await signIn.CanSignInAsync(outsider));
        Assert.False(await signIn.CanSignInAsync(superAdmin));
    }
}
