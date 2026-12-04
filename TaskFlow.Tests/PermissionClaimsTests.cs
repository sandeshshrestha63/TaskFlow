using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.Identity;
using TaskFlow.Models;
using Xunit;

public class PermissionClaimsTests
{
    [Fact]
    public async Task Employee_GetsOnlyPermissionsTheCompanyAlsoHas()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, ApplicationUserClaimsPrincipalFactory>();
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.EnsureCreated();
        var company = new Company { Name = "A" };
        db.Companies.Add(company);
        db.SaveChanges();

        await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole(Roles.Employee));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = "e@a", Email = "e@a", CompanyId = company.Id };
        var other = new ApplicationUser { UserName = "o@a", Email = "o@a", CompanyId = company.Id };
        await users.CreateAsync(user);
        await users.CreateAsync(other);
        await users.AddToRoleAsync(user, Roles.Employee);

        // Company may only view tasks. This employee was also given sprint management (not in the company set);
        // another employee was given project viewing, which must not leak to this one.
        db.RolePermissions.AddRange(
            new RolePermission { CompanyId = company.Id, Role = Roles.CompanyAdmin, Permission = Permissions.TasksView },
            new RolePermission { CompanyId = company.Id, Role = Roles.CompanyAdmin, Permission = Permissions.ProjectsView },
            new RolePermission { CompanyId = company.Id, Role = Roles.Employee, UserId = user.Id, Permission = Permissions.TasksView },
            new RolePermission { CompanyId = company.Id, Role = Roles.Employee, UserId = user.Id, Permission = Permissions.SprintsManage },
            new RolePermission { CompanyId = company.Id, Role = Roles.Employee, UserId = other.Id, Permission = Permissions.ProjectsView });
        db.SaveChanges();

        var principal = await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(user);

        Assert.Equal(new[] { Permissions.TasksView },
            principal.FindAll(Permissions.ClaimType).Select(c => c.Value).ToArray());
    }
}

public class TwoFactorRequiredTests
{
    // Admins without two-factor get the claim the request check acts on; turning it on (or being an employee) means none.
    [Fact]
    public async Task OnlyAdminsWithoutTwoFactor_AreMarked()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseSqlite(conn));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<AppDbContext>();
        services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, ApplicationUserClaimsPrincipalFactory>();
        using var sp = services.BuildServiceProvider();
        using var scope = sp.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(Roles.CompanyAdmin));
        await roles.CreateAsync(new IdentityRole(Roles.Employee));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var factory = scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>();

        async Task<bool> Marked(string email, string role, bool twoFactor)
        {
            var user = new ApplicationUser { UserName = email, Email = email, TwoFactorEnabled = twoFactor };
            await users.CreateAsync(user);
            await users.AddToRoleAsync(user, role);
            return (await factory.CreateAsync(user)).HasClaim(c => c.Type == CustomClaims.TwoFactorRequired);
        }

        Assert.True(await Marked("admin@a", Roles.CompanyAdmin, twoFactor: false));
        Assert.False(await Marked("admin2@a", Roles.CompanyAdmin, twoFactor: true));
        Assert.False(await Marked("emp@a", Roles.Employee, twoFactor: false));

        // A saved theme rides in the login so every device applies it (_ThemeScript); none saved, no claim.
        var themed = new ApplicationUser { UserName = "t@a", Email = "t@a", Theme = "dark" };
        await users.CreateAsync(themed);
        Assert.Equal("dark", (await factory.CreateAsync(themed)).FindFirst(CustomClaims.Theme)?.Value);
        var plain = new ApplicationUser { UserName = "p@a", Email = "p@a" };
        await users.CreateAsync(plain);
        Assert.Null((await factory.CreateAsync(plain)).FindFirst(CustomClaims.Theme));
    }
}
