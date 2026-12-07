using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using TaskFlow.Data;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using Xunit;

public class BillingTests
{
    static readonly DateTime Today = new(2026, 12, 7);

    [Fact]
    public void Limits_ComeFromThePlan_UnlessTheCompanyHasItsOwnDeal()
    {
        var plan = new SubscriptionPlan { Name = "Starter", MaxPeople = 5, MaxProjects = 3 };
        Assert.Equal((5, 3), new Company { Plan = plan }.Limits());
        Assert.Equal((40, 3), new Company { Plan = plan, CustomMaxPeople = 40 }.Limits());
        Assert.Equal(((int?)null, (int?)null), new Company().Limits());   // no plan: unlimited (companies from before billing)
        Assert.Null(Company.PlanRefusal(5, "Starter", person: true, current: 4));
        Assert.NotNull(Company.PlanRefusal(5, "Starter", person: true, current: 5));
        Assert.Null(Company.PlanRefusal(null, "Business", person: false, current: 10000));
    }

    [Theory]
    [InlineData(null, null, BillingState.None, null)]
    [InlineData("2026-12-20", null, BillingState.Trial, "2026-12-20")]
    [InlineData("2026-12-01", null, BillingState.Overdue, "2026-12-08")]   // trial ended, within the 7 grace days
    [InlineData("2026-11-29", null, BillingState.Expired, "2026-11-29")]   // 8 days after: read-only
    [InlineData("2026-11-01", "2026-12-07", BillingState.Active, "2026-12-07")] // paid until today: still active
    [InlineData(null, "2026-11-30", BillingState.Overdue, "2026-12-07")]
    [InlineData(null, "2026-11-29", BillingState.Expired, "2026-11-29")]
    public void Billing_State(string? trialEnds, string? paidUntil, BillingState state, string? date)
    {
        var company = new Company { TrialEndsOn = trialEnds == null ? null : DateTime.Parse(trialEnds), PaidUntil = paidUntil == null ? null : DateTime.Parse(paidUntil) };
        Assert.Equal((state, date == null ? (DateTime?)null : DateTime.Parse(date)), company.Billing(Today));
    }

    [Fact]
    public void Payment_ContinuesThePaidPeriod_UnlessItRanOutLongAgo()
    {
        var monthly = new Company { PaidUntil = new DateTime(2026, 12, 3) };                       // 4 days late: within grace
        Assert.Equal((new DateTime(2026, 12, 4), new DateTime(2027, 1, 3)), monthly.NextPeriod(Today));
        var lapsed = new Company { PaidUntil = new DateTime(2026, 10, 1) };                         // long gone: starts today
        Assert.Equal((Today, new DateTime(2027, 1, 6)), lapsed.NextPeriod(Today));
        var yearly = new Company { BillingCycle = BillingCycle.Yearly };                            // first payment (after a trial)
        Assert.Equal((Today, new DateTime(2027, 12, 6)), yearly.NextPeriod(Today));
    }

    // An expired company can't change anything, except people's own login row (theme, signing in).
    [Fact]
    public void ReadOnlyCompany_RefusesChanges_ButNotYourOwnLogin()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        int companyId;
        using (var seed = new AppDbContext(options))
        {
            seed.Database.EnsureCreated();
            var c = new Company { Name = "Lapsed" };
            seed.Companies.Add(c);
            seed.SaveChanges();
            companyId = c.Id;
            seed.Users.Add(new ApplicationUser { UserName = "u@x", Email = "u@x", CompanyId = companyId });
            seed.SaveChanges();
        }
        var user = Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == companyId && u.IsCompanyReadOnly);
        using var db = new AppDbContext(options, user);
        db.Employees.Add(new Employee { CompanyId = companyId, FirstName = "a", LastName = "b", Email = "e@x" });
        Assert.Throws<UnauthorizedAccessException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Users.Single().Theme = "dark";
        db.SaveChanges();
    }

    // 7 days before the end, the company admins get one email per date; it goes on the billing timeline.
    [Fact]
    public async Task Reminder_SevenDaysBefore_OncePerDate()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var plan = new SubscriptionPlan { Name = "Starter" };
        var company = new Company { Name = "Acme", TimeZoneId = "UTC", Plan = plan, PaidUntil = Today.AddDays(6) };
        db.Companies.Add(company);
        db.SaveChanges();
        var admin = new ApplicationUser { UserName = "boss@x", Email = "boss@x", CompanyId = company.Id, IsActive = true };
        var role = new Microsoft.AspNetCore.Identity.IdentityRole(TaskFlow.Constants.Roles.CompanyAdmin);
        db.Users.Add(admin);
        db.Roles.Add(role);
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = admin.Id, RoleId = role.Id });
        db.SaveChanges();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Host"] = "smtp.x" }).Build();
        var email = new Mock<IEmailSender>();

        Assert.Equal(1, await DueDateReminderService.SendBillingRemindersAsync(db, email.Object, config, Today.AddHours(9)));
        Assert.Equal(0, await DueDateReminderService.SendBillingRemindersAsync(db, email.Object, config, Today.AddHours(10)));
        email.Verify(e => e.SendEmailAsync("boss@x", It.Is<string>(s => s.Contains("renews")), It.IsAny<string>()), Times.Once);
        Assert.Contains(db.PermissionChangeLogs, l => l.CompanyId == company.Id && l.Change.StartsWith("Billing: Reminder"));
    }
}
