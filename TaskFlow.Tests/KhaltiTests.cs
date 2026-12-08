using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using TaskFlow.Data;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.Services;
using Xunit;

public class KhaltiTests
{
    // Answers like Khalti's sandbox; remembers what it was sent.
    private class FakeKhalti : HttpMessageHandler
    {
        public string LookupStatus = "Completed";
        public readonly List<(string Path, string Auth, string Body)> Calls = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString() ?? request.Headers.GetValues("Authorization").First(), await request.Content!.ReadAsStringAsync(ct)));
            var json = request.RequestUri.AbsolutePath.EndsWith("initiate/")
                ? """{"pidx":"PIDX1","payment_url":"https://test-pay.khalti.com/?pidx=PIDX1","expires_in":1800}"""
                : $$"""{"pidx":"PIDX1","total_amount":200000,"status":"{{LookupStatus}}","transaction_id":"TXN9","fee":0,"refunded":false}""";
            var code = LookupStatus is "Expired" or "User canceled" && request.RequestUri.AbsolutePath.EndsWith("lookup/") ? HttpStatusCode.BadRequest : HttpStatusCode.OK;
            return new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static KhaltiClient Client(FakeKhalti fake) => new(new HttpClient(fake),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Khalti:SecretKey"] = "test-secret" }).Build());

    [Fact]
    public async Task Initiate_SendsPaisaAndTheKey_AndReturnsKhaltisPage()
    {
        var fake = new FakeKhalti();
        var (url, pidx, error) = await Client(fake).InitiateAsync(200000, "TF-7-1", "TaskFlow Starter", "https://x/back", "https://x", "Ann", "a@x");
        Assert.Null(error);
        Assert.Equal(("https://test-pay.khalti.com/?pidx=PIDX1", "PIDX1"), (url, pidx));
        var call = fake.Calls.Single();
        Assert.EndsWith("/api/v2/epayment/initiate/", call.Path);
        Assert.Equal("Key test-secret", call.Auth);
        Assert.Contains("\"amount\":200000", call.Body);
    }

    private static (AppDbContext Db, Company Company) Setup(SqliteConnection conn, bool readOnlyUser)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        int id;
        using (var seed = new AppDbContext(options))
        {
            seed.Database.EnsureCreated();
            var c = new Company { Name = "Acme", TimeZoneId = "UTC", Plan = new SubscriptionPlan { Name = "Starter", PriceMonthly = 2000 }, PendingKhaltiPidx = "PIDX1" };
            seed.Companies.Add(c);
            seed.SaveChanges();
            id = c.Id;
        }
        var user = Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == id && u.IsCompanyReadOnly == readOnlyUser);
        var db = new AppDbContext(options, user);
        return (db, db.Companies.Include(c => c.Plan).Single());
    }

    // Recorded once (the return page and the hourly check can both get here), even for a company that's read-only.
    [Fact]
    public async Task Completed_IsRecordedOnce_EvenWhenReadOnly()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company) = Setup(conn, readOnlyUser: true);
        var khalti = Client(new FakeKhalti());

        Assert.StartsWith("Payment received", await khalti.ConfirmAsync(db, company, "PIDX1", "Ann"));
        company.PendingKhaltiPidx = "PIDX1";   // as if the hourly check ran on stale data
        await khalti.ConfirmAsync(db, company, "PIDX1", "Khalti (automatic check)");

        var payment = db.Payments.Single();
        Assert.Equal((2000m, "NPR", "Khalti", "TXN9 / PIDX1"), (payment.Amount, payment.Currency, payment.Method, payment.Reference));
        Assert.Null(company.PendingKhaltiPidx);
        Assert.Equal(payment.PeriodTo, company.PaidUntil);
        Assert.Contains(db.PermissionChangeLogs, l => l.Change.StartsWith("Billing: Payment of NPR 2,000"));
    }

    // Less than the plan's price for the period: not applied, left on the timeline to check by hand.
    [Fact]
    public async Task PaidLessThanThePrice_IsNotApplied()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company) = Setup(conn, readOnlyUser: false);
        company.BillingCycle = TaskFlow.Helpers.BillingCycle.Yearly;
        company.Plan!.PriceYearly = 20000;                     // Khalti says Rs 2,000 was paid

        Assert.Contains("doesn't match", await Client(new FakeKhalti()).ConfirmAsync(db, company, "PIDX1", "Ann"));
        Assert.Empty(db.Payments);
        Assert.Null(company.PaidUntil);
        Assert.Null(company.PendingKhaltiPidx);
        Assert.Contains(db.PermissionChangeLogs, l => l.Change.Contains("less than what's due"));
    }

    private class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("No route to host");
    }

    // Khalti down: a message, never an error page; the payment stays pending for the next check.
    [Fact]
    public async Task KhaltiUnreachable_GivesAMessage_AndKeepsThePaymentPending()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company) = Setup(conn, readOnlyUser: false);
        var khalti = new KhaltiClient(new HttpClient(new Unreachable()),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Khalti:SecretKey"] = "k" }).Build());

        Assert.Contains("couldn't be reached", await khalti.ConfirmAsync(db, company, "PIDX1", "Ann"));
        Assert.Equal("PIDX1", company.PendingKhaltiPidx);
        Assert.NotNull((await khalti.InitiateAsync(200000, "o", "n", "https://x/b", "https://x", null, null)).Error);
    }

    // The database itself refuses a second record of the same online payment (return page and hourly check racing).
    [Fact]
    public void SamePaymentTwice_IsRefusedByTheDatabase()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company) = Setup(conn, readOnlyUser: false);
        Payment Copy() => new() { CompanyId = company.Id, Amount = 1, Currency = "NPR", Method = "Khalti", Reference = "TXN / P", PlanName = "x", RecordedBy = "x" };
        db.Payments.Add(Copy());
        db.SaveChanges();
        db.Payments.Add(Copy());
        Assert.Throws<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task AnotherPidx_OrCancelled_RecordsNothing()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company) = Setup(conn, readOnlyUser: false);
        var fake = new FakeKhalti { LookupStatus = "User canceled" };
        var khalti = Client(fake);

        Assert.Null(await khalti.ConfirmAsync(db, company, "SOMEONE-ELSES", "Ann"));   // not our pending payment: not even looked up
        Assert.Empty(fake.Calls);
        Assert.Contains("cancelled", await khalti.ConfirmAsync(db, company, "PIDX1", "Ann"));
        Assert.Empty(db.Payments);
        Assert.Null(company.PendingKhaltiPidx);
        Assert.Null(company.PaidUntil);
    }
}
