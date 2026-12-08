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

    // Prices include VAT: 13% of NPR 2,000 inclusive is 230.09, and the parts always add back up to the total.
    [Theory]
    [InlineData(2000, 13, 1769.91, 230.09)]
    [InlineData(1500, 0, 1500, 0)]
    [InlineData(0.01, 13, 0.01, 0)]
    public void SplitVat_AddsUpToTheTotal(decimal total, decimal percent, decimal taxable, decimal vat)
    {
        Assert.Equal((taxable, vat), Payment.SplitVat(total, percent));
    }

    // Billing:AutoInvoiceDays before the end: one invoice for the plan's price, emailed, once per due date. A cancelled one
    // isn't sent again; after the next payment the next period gets its own.
    [Fact]
    public async Task AutoInvoice_OncePerDueDate()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        var company = new Company { Name = "Acme", TimeZoneId = "UTC", Plan = new SubscriptionPlan { Name = "Starter", PriceMonthly = 2000 }, PaidUntil = Today.AddDays(12) };
        db.Companies.Add(company);
        db.SaveChanges();
        var admin = new ApplicationUser { UserName = "boss@x", Email = "boss@x", CompanyId = company.Id, IsActive = true };
        var role = new Microsoft.AspNetCore.Identity.IdentityRole(TaskFlow.Constants.Roles.CompanyAdmin);
        db.Users.Add(admin);
        db.Roles.Add(role);
        db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = admin.Id, RoleId = role.Id });
        db.SaveChanges();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Host"] = "smtp.x", ["Billing:AutoInvoiceDays"] = "10" }).Build();
        var email = new Mock<IEmailSender>();

        Assert.Equal(0, await DueDateReminderService.SendAutoInvoicesAsync(db, email.Object, config, Today));            // 12 days out
        Assert.Equal(1, await DueDateReminderService.SendAutoInvoicesAsync(db, email.Object, config, Today.AddDays(3)));
        Assert.Equal(0, await DueDateReminderService.SendAutoInvoicesAsync(db, email.Object, config, Today.AddDays(4)));
        var invoice = db.Invoices.Single();
        Assert.Equal((2000m, Today.AddDays(12), Today.AddDays(13)), (invoice.Amount, invoice.DueOn, invoice.PeriodFrom));
        email.Verify(e => e.SendEmailAsync("boss@x", It.Is<string>(s => s.Contains(invoice.Number)), It.IsAny<string>()), Times.Once);
        Assert.Contains(db.PermissionChangeLogs, l => l.Change.StartsWith($"Billing: Invoice {invoice.Number} sent"));

        invoice.Status = Invoice.Cancelled;
        db.SaveChanges();
        Assert.Equal(0, await DueDateReminderService.SendAutoInvoicesAsync(db, email.Object, config, Today.AddDays(5)));

        company.PaidUntil = Today.AddDays(12).AddMonths(1);   // paid for the next month
        db.SaveChanges();
        Assert.Equal(1, await DueDateReminderService.SendAutoInvoicesAsync(db, email.Object, config, company.PaidUntil.Value.AddDays(-5)));
    }

    // Who may switch plans themselves, and when a smaller plan doesn't fit.
    [Fact]
    public void PlanChange_RefusedWhenItDoesNotFitOrIsNotTheirsToChange()
    {
        var small = new SubscriptionPlan { Name = "Small", MaxPeople = 3, MaxProjects = 2, IsActive = true };
        var company = new Company { Name = "Acme", PlanId = 1 };
        Assert.Null(company.PlanChangeRefusal(small, 3, 2));
        Assert.Contains("allows 3 active people", company.PlanChangeRefusal(small, 4, 1));
        Assert.Contains("allows 2 projects", company.PlanChangeRefusal(small, 1, 3));
        Assert.Contains("isn't offered", company.PlanChangeRefusal(new SubscriptionPlan { Name = "Old", IsActive = false }, 1, 1));
        Assert.Contains("still being checked", new Company { Name = "A", PlanId = 1, PendingEsewaId = "x" }.PlanChangeRefusal(small, 1, 1));
        Assert.Contains("own deal", new Company { Name = "A", PlanId = 1, CustomMaxPeople = 50 }.PlanChangeRefusal(small, 1, 1));
        Assert.Contains("isn't billed", new Company { Name = "A" }.PlanChangeRefusal(small, 1, 1));
    }

    // The owner hears about company actions only when Billing:NotifyEmail (and email) is set; names are HTML-encoded.
    [Fact]
    public async Task NotifyOwner_OnlyWhenAddressIsSet()
    {
        var company = new Company { Id = 7, Name = "<b>Acme</b>" };
        var email = new Mock<IEmailSender>();
        IConfiguration Config(string? to) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["Email:Host"] = "smtp.x", ["Billing:NotifyEmail"] = to, ["App:PublicUrl"] = "https://tasks.example.com" }).Build();

        await DueDateReminderService.NotifyOwnerAsync(email.Object, Config(null), company, "Downloaded all its data");
        email.VerifyNoOtherCalls();

        await DueDateReminderService.NotifyOwnerAsync(email.Object, Config("owner@x"), company, "Downloaded all its data");
        email.Verify(e => e.SendEmailAsync("owner@x", It.Is<string>(s => s.Contains("Downloaded all its data")),
            It.Is<string>(b => b.Contains("&lt;b&gt;Acme") && b.Contains("https://tasks.example.com/Company/Billing/7"))), Times.Once);
    }

    // Sign-up plan: the one named in Billing:SignupPlan if it's offered, else the cheapest offered; none = no sign-up.
    [Fact]
    public async Task SignupPlan_NamedElseCheapestOffered()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();
        IConfiguration Config(string? plan) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Billing:SignupPlan"] = plan }).Build();
        Task<SubscriptionPlan?> Pick(string? plan) => TaskFlow.Areas.Identity.Pages.Account.SignupModel.SignupPlanAsync(db, Config(plan));

        Assert.Null(await Pick(null));
        db.SubscriptionPlans.AddRange(
            new SubscriptionPlan { Name = "Pro", PriceMonthly = 5000, IsActive = true },
            new SubscriptionPlan { Name = "Starter", PriceMonthly = 1000, IsActive = true },
            new SubscriptionPlan { Name = "Old", PriceMonthly = 10, IsActive = false });
        db.SaveChanges();
        Assert.Equal("Starter", (await Pick(null))!.Name);
        Assert.Equal("Pro", (await Pick("Pro"))!.Name);
        Assert.Equal("Starter", (await Pick("Old"))!.Name);   // not offered any more
    }

    // An announcement shows from its start until its end (no end: until ended by hand).
    [Fact]
    public void Announcement_ShowsBetweenStartAndEnd()
    {
        var now = new DateTime(2026, 12, 8, 12, 0, 0);
        Assert.True(new Announcement { StartsUtc = now.AddHours(-1) }.IsShowing(now));
        Assert.False(new Announcement { StartsUtc = now.AddHours(1) }.IsShowing(now));
        Assert.True(new Announcement { StartsUtc = now.AddHours(-1), EndsUtc = now.AddMinutes(1) }.IsShowing(now));
        Assert.False(new Announcement { StartsUtc = now.AddHours(-1), EndsUtc = now }.IsShowing(now));
    }
}
