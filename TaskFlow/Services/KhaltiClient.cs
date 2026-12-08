using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    // Khalti web checkout (KPG-2, docs.khalti.com/khalti-epayment): start a payment, send the person to Khalti, and on their
    // return (or later) confirm it with a server-side lookup. Only "Completed" counts as paid. Amounts are in paisa.
    // Settings: Khalti:SecretKey (a secret) and Khalti:BaseUrl (sandbox https://dev.khalti.com/api/v2/, live https://khalti.com/api/v2/).
    public class KhaltiClient
    {
        private readonly HttpClient _http;
        private readonly string? _secretKey;

        public KhaltiClient(HttpClient http, IConfiguration config)
        {
            _http = http;
            _secretKey = config["Khalti:SecretKey"];
            _http.BaseAddress ??= new Uri(config["Khalti:BaseUrl"] ?? "https://dev.khalti.com/api/v2/");
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_secretKey);

        public const int MinimumPaisa = 1000; // Khalti refuses less than Rs 10

        private record InitiateResponse([property: JsonPropertyName("pidx")] string? Pidx, [property: JsonPropertyName("payment_url")] string? PaymentUrl);
        private record LookupResponse([property: JsonPropertyName("status")] string? Status, [property: JsonPropertyName("total_amount")] long TotalAmount,
            [property: JsonPropertyName("transaction_id")] string? TransactionId);

        private HttpRequestMessage Post(string path, object body) => new(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body),
            Headers = { { "Authorization", $"Key {_secretKey}" } }
        };

        // Returns where to send the person (and the payment's pidx), or a message why Khalti refused.
        public async Task<(string? PaymentUrl, string? Pidx, string? Error)> InitiateAsync(long amountPaisa, string orderId, string orderName,
            string returnUrl, string websiteUrl, string? name, string? email)
        {
            try { return await InitiateCoreAsync(amountPaisa, orderId, orderName, returnUrl, websiteUrl, name, email); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                return (null, null, "Khalti can't be reached right now. Please try again in a few minutes, or pay another way.");
            }
        }

        private async Task<(string? PaymentUrl, string? Pidx, string? Error)> InitiateCoreAsync(long amountPaisa, string orderId, string orderName,
            string returnUrl, string websiteUrl, string? name, string? email)
        {
            using var response = await _http.SendAsync(Post("epayment/initiate/", new
            {
                return_url = returnUrl, website_url = websiteUrl, amount = amountPaisa,
                purchase_order_id = orderId, purchase_order_name = orderName,
                customer_info = new { name, email }
            }));
            if (!response.IsSuccessStatusCode)
                return (null, null, $"Khalti didn't accept the payment ({(int)response.StatusCode}). Please try again, or pay another way.");
            var body = await response.Content.ReadFromJsonAsync<InitiateResponse>();
            return body?.PaymentUrl is string url && body.Pidx is string pidx ? (url, pidx, null) : (null, null, "Khalti didn't send a payment link. Please try again.");
        }

        // Khalti's final word on a payment: its status ("Completed", "Pending", "Initiated", "User canceled", "Expired",
        // "Refunded"...), the amount in paisa and the transaction id. Expired and canceled come back as HTTP 400 with a body.
        public async Task<(string Status, long TotalPaisa, string? TransactionId)?> LookupAsync(string pidx)
        {
            // Unreachable or unreadable: null, and the caller says "we'll check again" (the hourly job retries).
            try
            {
                using var response = await _http.SendAsync(Post("epayment/lookup/", new { pidx }));
                var body = await response.Content.ReadFromJsonAsync<LookupResponse>();
                return body?.Status is string status ? (status, body.TotalAmount, body.TransactionId) : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return null;
            }
        }

        // Checks the company's pending Khalti payment (only that one: a pidx from elsewhere is ignored) and records it once
        // when it's Completed, exactly like a payment the SuperAdmin records. Clears the pending payment once it's settled
        // either way. Returns what happened, for the person: null when there was nothing to check.
        public async Task<string?> ConfirmAsync(AppDbContext db, Company company, string pidx, string recordedBy)
        {
            if (company.PendingKhaltiPidx != pidx)
                return null;
            var result = await LookupAsync(pidx);
            if (result is not var (status, paisa, transactionId))
                return "Khalti couldn't be reached to confirm the payment. We'll check again shortly.";

            if (status == "Completed")
                return await PaymentRecorder.ApplyVerifiedAsync(db, company, "Khalti", $"{transactionId} / {pidx}", paisa / 100m, recordedBy);
            if (status is "Pending" or "Initiated")
                return "Khalti is still processing the payment. It will show here as soon as it's confirmed.";

            // User canceled, Expired, Refunded...: nothing was paid.
            company.PendingKhaltiPidx = null;
            db.AllowWhileReadOnly = true;
            await db.SaveChangesAsync();
            return status == "User canceled" ? "The Khalti payment was cancelled. Nothing was charged." : $"The Khalti payment didn't go through ({status}). Nothing was recorded.";
        }
    }
}
