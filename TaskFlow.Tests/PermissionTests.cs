using System.Security.Claims;
using TaskFlow.Constants;
using Xunit;

public class PermissionTests
{
    private static ClaimsPrincipal User(string role, params string[] permissions) =>
        new(new ClaimsIdentity(
            permissions.Select(p => new Claim(Permissions.ClaimType, p)).Append(new Claim(ClaimTypes.Role, role)),
            "test"));

    [Fact]
    public void Employee_WithoutPermission_IsDenied() =>
        Assert.False(Permissions.Has(User(Roles.Employee, Permissions.TasksView), Permissions.SprintsManage));

    [Fact]
    public void Employee_WithPermission_IsAllowed() =>
        Assert.True(Permissions.Has(User(Roles.Employee, Permissions.SprintsManage), Permissions.SprintsManage));

    [Fact]
    public void CompanyAdmin_WithCompanyFeature_IsAllowed() =>
        Assert.True(Permissions.Has(User(Roles.CompanyAdmin, Permissions.SettingsManage), Permissions.SettingsManage));

    [Fact]
    public void CompanyAdmin_WithoutCompanyFeature_IsDenied() =>
        Assert.False(Permissions.Has(User(Roles.CompanyAdmin, Permissions.TasksView), Permissions.SprintsView));

    [Fact]
    public void SuperAdmin_NotAllowedOnCompanyPages() =>
        Assert.False(Permissions.Has(User(Roles.SuperAdmin), Permissions.ProjectsView));

    [Fact]
    public void EmployeeDefaults_AreKnownPermissions() =>
        Assert.All(Permissions.EmployeeDefaults, p => Assert.Contains(p, Permissions.All.Keys));
}
