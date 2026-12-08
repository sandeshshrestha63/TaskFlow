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

public class EsewaTests
{
    // Answers eSewa's status check; remembers the address it was asked.
    private class FakeEsewa : HttpMessageHandler
    {
        public string Status = "COMPLETE";
        public string? LastUrl;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            LastUrl = request.RequestUri!.ToString();
            var json = $$"""{"product_code":"EPAYTEST","transaction_uuid":"x","total_amount":2000.0,"status":"{{Status}}","ref_id":"REF7"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private static EsewaClient Client(HttpMessageHandler handler) => new(new HttpClient(handler),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Esewa:SecretKey"] = "8gBm/:&EnhH.1/q" }).Build());

    // HMAC-SHA256 with the secret, base64; the expected value was computed separately with OpenSSL.
    [Fact]
    public void Signature_IsHmacSha256Base64()
    {
        Assert.Equal("5DZywcrTKD0gia/rsSMcrRHmJl+4Tbol6S+lWgdJ94E=",
            Client(new FakeEsewa()).Sign("total_amount=100,transaction_uuid=11-201-13,product_code=EPAYTEST"));
    }

    [Fact]
    public void Form_IsSignedOverTotalIdAndProductCode_AndTheIdCarriesTheAmount()
    {
        var esewa = Client(new FakeEsewa());
        var id = EsewaClient.NewTransactionId(7, 2000m);
        Assert.Equal(2000m, EsewaClient.AmountOf(id));
        var form = esewa.FormFields(id, "https://x/ok", "https://x/no");
        Assert.Equal(("2000", "2000", "EPAYTEST", "total_amount,transaction_uuid,product_code"),
            (form["amount"], form["total_amount"], form["product_code"], form["signed_field_names"]));
        Assert.Equal(esewa.Sign($"total_amount=2000,transaction_uuid={id},product_code=EPAYTEST"), form["signature"]);
    }

    private static (AppDbContext Db, Company Company, string Id) Setup(SqliteConnection conn)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var id = EsewaClient.NewTransactionId(1, 2000m);
        int companyId;
        using (var seed = new AppDbContext(options))
        {
            seed.Database.EnsureCreated();
            var c = new Company { Name = "Acme", TimeZoneId = "UTC", Plan = new SubscriptionPlan { Name = "Starter", PriceMonthly = 2000 }, PendingEsewaId = id };
            seed.Companies.Add(c);
            seed.SaveChanges();
            companyId = c.Id;
        }
        var db = new AppDbContext(options, Mock.Of<ICurrentUserServices>(u => u.IsAuthenticated && u.CompanyId == companyId && u.IsCompanyReadOnly));
        return (db, db.Companies.Include(c => c.Plan).Single(), id);
    }

    // COMPLETE: recorded once (even for a read-only company), via the status check, with eSewa's ref id.
    [Fact]
    public async Task Complete_IsRecordedOnce()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company, id) = Setup(conn);
        var fake = new FakeEsewa();
        var esewa = Client(fake);

        Assert.StartsWith("Payment received", await esewa.ConfirmAsync(db, company, id, "Ann"));
        Assert.Contains($"total_amount=2000&transaction_uuid={id}", fake.LastUrl);
        company.PendingEsewaId = id;
        await esewa.ConfirmAsync(db, company, id, "eSewa (automatic check)");

        var payment = db.Payments.Single();
        Assert.Equal((2000m, "eSewa", $"REF7 / {id}"), (payment.Amount, payment.Method, payment.Reference));
        Assert.Null(company.PendingEsewaId);
    }

    [Fact]
    public async Task NotPaid_OrSomeoneElsesId_RecordsNothing()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company, id) = Setup(conn);
        var fake = new FakeEsewa { Status = "PENDING" };
        var esewa = Client(fake);

        Assert.Null(await esewa.ConfirmAsync(db, company, "TF-99-20260101000000-1", "Ann"));   // not ours: not even asked
        Assert.Null(fake.LastUrl);
        Assert.Contains("still processing", await esewa.ConfirmAsync(db, company, id, "Ann"));
        Assert.Equal(id, company.PendingEsewaId);                                                // kept for the next check
        fake.Status = "CANCELED";
        Assert.Contains("wasn't completed", await esewa.ConfirmAsync(db, company, id, "Ann"));
        Assert.Null(company.PendingEsewaId);
        Assert.Empty(db.Payments);
    }

    // An open invoice sets what's due (here a discount below the plan's price); a payment settles the one due first only.
    [Fact]
    public async Task Invoice_SetsAmountDue_AndPaymentSettlesTheOldest()
    {
        using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var (db, company, _) = Setup(conn);
        Invoice Make(decimal amount, int dueInDays) => new()
        {
            CompanyId = company.Id, Amount = amount, IssuedOn = DateTime.UtcNow.Date, DueOn = DateTime.UtcNow.Date.AddDays(dueInDays), PlanName = "Starter"
        };
        var later = Make(1800, 30);
        var first = Make(1500, 5);
        db.AllowWhileReadOnly = true;
        db.Invoices.AddRange(later, first);
        db.SaveChanges();
        db.AllowWhileReadOnly = false;

        Assert.Equal(1500m, await PaymentRecorder.AmountDueAsync(db, company));
        Assert.Contains("doesn't match", await PaymentRecorder.ApplyVerifiedAsync(db, company, "eSewa", "R1", 1400m, "Ann"));
        Assert.Equal(Invoice.Open, first.Status);

        Assert.StartsWith("Payment received", await PaymentRecorder.ApplyVerifiedAsync(db, company, "eSewa", "R2", 1500m, "Ann"));
        Assert.Equal((Invoice.Paid, db.Payments.Single().Id), (first.Status, first.PaymentId!.Value));
        Assert.Equal(Invoice.Open, later.Status);
        Assert.Equal(1800m, await PaymentRecorder.AmountDueAsync(db, company));
    }
}
