using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    // What Khalti and eSewa share once the provider has confirmed a payment: check it covers the price, record it once
    // (a unique index on Payments makes a second record impossible even in a race), write the timeline, and save.
    // Saving is allowed even for a read-only company: paying is how it gets out of read-only.
    public static class PaymentRecorder
    {
        public const string Paid = "Payment received";

        // amount in rupees; reference = the provider's ids, unique per payment. Returns the message for the person.
        public static async Task<string> ApplyVerifiedAsync(AppDbContext db, Company company, string method, string reference, decimal amount, string recordedBy)
        {
            company.PendingKhaltiPidx = null;
            company.PendingEsewaId = null;
            db.AllowWhileReadOnly = true;
            if (await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == company.Id && p.Method == method && p.Reference == reference))
            {
                await db.SaveChangesAsync();
                return $"{Paid} with {method}. Thank you! You're paid until {company.PaidUntil:dd MMM yyyy}.";
            }

            // Less than what's due (the open invoice, else the plan's price; changed meanwhile, or something's wrong): don't
            // extend the subscription; leave it on the timeline for the SuperAdmin to sort out by hand.
            var price = await AmountDueAsync(db, company);
            if (amount < price)
            {
                db.PermissionChangeLogs.Add(new PermissionChangeLog
                {
                    CompanyId = company.Id, ChangedBy = recordedBy,
                    Change = $"Billing: {method} payment of NPR {amount:#,0.##} ({reference}) is less than what's due, NPR {price:#,0.##}; not applied, check it by hand"
                });
                await db.SaveChangesAsync();
                return $"{method} received a payment that doesn't match your plan's price, so it hasn't been applied yet. TaskFlow will check it and get back to you.";
            }

            var payment = company.RecordPayment(amount, "NPR", company.LocalToday(DateTime.UtcNow), method, reference, recordedBy);
            db.Payments.Add(payment);
            await SettleInvoiceAsync(db, payment);
            db.PermissionChangeLogs.Add(new PermissionChangeLog { CompanyId = company.Id, ChangedBy = recordedBy, Change = Company.PaymentAuditText(payment) });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                // Recorded at the same moment by the return page or the hourly check (the unique index refused this copy):
                // that one counts. Anything else is a real failure.
                db.ChangeTracker.Clear();
                if (!await db.Payments.IgnoreQueryFilters().AnyAsync(p => p.CompanyId == company.Id && p.Method == method && p.Reference == reference))
                    throw;
            }
            return $"{Paid} with {method}. Thank you! You're paid until {company.PaidUntil:dd MMM yyyy}.";
        }

        // The invoice a payment pays now: the open one due first.
        public static Task<Invoice?> OpenInvoiceAsync(AppDbContext db, int companyId) =>
            db.Invoices.IgnoreQueryFilters().Where(i => i.CompanyId == companyId && i.Status == Invoice.Open)
                .OrderBy(i => i.DueOn).ThenBy(i => i.Id).FirstOrDefaultAsync();

        // What to pay online: the open invoice (the SuperAdmin may have set its own amount), else the plan's price.
        public static async Task<decimal> AmountDueAsync(AppDbContext db, Company company) =>
            (await OpenInvoiceAsync(db, company.Id))?.Amount ?? company.Price;

        // A payment settles the open invoice due first. Call before saving the payment.
        public static async Task SettleInvoiceAsync(AppDbContext db, Payment payment)
        {
            if (await OpenInvoiceAsync(db, payment.CompanyId) is Invoice invoice)
                (invoice.Status, invoice.Payment) = (Invoice.Paid, payment);
        }
    }
}
