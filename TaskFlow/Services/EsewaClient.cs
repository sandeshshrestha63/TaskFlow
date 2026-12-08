using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TaskFlow.Data;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    // eSewa ePay v2: a form signed with HMAC-SHA256 is posted to eSewa, the person pays and comes back, and the payment is
    // confirmed with eSewa's status check (what comes back in the address isn't trusted). Only "COMPLETE" counts as paid.
    // Settings (defaults are eSewa's test environment): Esewa:SecretKey, Esewa:ProductCode (EPAYTEST),
    // Esewa:FormUrl (https://rc-epay.esewa.com.np/api/epay/main/v2/form), Esewa:StatusUrl (https://rc.esewa.com.np/api/epay/transaction/status/).
    public class EsewaClient
    {
        private readonly HttpClient _http;
        private readonly string? _secretKey;
        public string ProductCode { get; }
        public string FormUrl { get; }
        private readonly string _statusUrl;

        public EsewaClient(HttpClient http, IConfiguration config)
        {
            _http = http;
            _secretKey = config["Esewa:SecretKey"];
            ProductCode = config["Esewa:ProductCode"] ?? "EPAYTEST";
            FormUrl = config["Esewa:FormUrl"] ?? "https://rc-epay.esewa.com.np/api/epay/main/v2/form";
            _statusUrl = config["Esewa:StatusUrl"] ?? "https://rc.esewa.com.np/api/epay/transaction/status/";
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_secretKey);

        // eSewa's signature: base64 of HMAC-SHA256(secret, "total_amount=…,transaction_uuid=…,product_code=…").
        public string Sign(string message) =>
            Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(_secretKey ?? ""), Encoding.UTF8.GetBytes(message)));

        // Amounts as eSewa sees them: plain rupees with no trailing zeros ("2000", "1999.5"); signed and checked as written.
        public static string Amount(decimal rupees) => rupees.ToString("0.##", CultureInfo.InvariantCulture);

        // Our id for a payment, unique, and carrying the amount (the status check needs it): TF-7-20261208093000-200000.
        public static string NewTransactionId(int companyId, decimal rupees) => $"TF-{companyId}-{DateTime.UtcNow:yyyyMMddHHmmss}-{(long)Math.Round(rupees * 100)}";
        public static decimal AmountOf(string transactionId) =>
            long.TryParse(transactionId[(transactionId.LastIndexOf('-') + 1)..], out var paisa) ? paisa / 100m : 0;

        // The fields of the form posted to eSewa (the browser posts it; see Views/CompanyAdmin/PayWithEsewa.cshtml).
        public Dictionary<string, string> FormFields(string transactionId, string successUrl, string failureUrl)
        {
            var total = Amount(AmountOf(transactionId));
            return new()
            {
                ["amount"] = total, ["tax_amount"] = "0", ["product_service_charge"] = "0", ["product_delivery_charge"] = "0",
                ["total_amount"] = total, ["transaction_uuid"] = transactionId, ["product_code"] = ProductCode,
                ["success_url"] = successUrl, ["failure_url"] = failureUrl,
                ["signed_field_names"] = "total_amount,transaction_uuid,product_code",
                ["signature"] = Sign($"total_amount={total},transaction_uuid={transactionId},product_code={ProductCode}")
            };
        }

        private record StatusResponse([property: JsonPropertyName("status")] string? Status, [property: JsonPropertyName("ref_id")] string? RefId);

        // eSewa's word on a payment: COMPLETE, PENDING, AMBIGUOUS, NOT_FOUND, CANCELED, FULL_REFUND, PARTIAL_REFUND...
        // Null when eSewa can't be reached or answers something unreadable (the caller says "we'll check again").
        public async Task<(string Status, string? RefId)?> StatusAsync(string transactionId)
        {
            var url = $"{_statusUrl}?product_code={Uri.EscapeDataString(ProductCode)}&total_amount={Amount(AmountOf(transactionId))}&transaction_uuid={Uri.EscapeDataString(transactionId)}";
            try
            {
                var body = await _http.GetFromJsonAsync<StatusResponse>(url);
                return body?.Status is string status ? (status, body.RefId) : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                return null;
            }
        }

        // Checks the company's pending eSewa payment (only that one) and records it once when it's COMPLETE.
        // Returns what happened, for the person; null when there was nothing to check.
        public async Task<string?> ConfirmAsync(AppDbContext db, Company company, string transactionId, string recordedBy)
        {
            if (company.PendingEsewaId != transactionId)
                return null;
            var result = await StatusAsync(transactionId);
            if (result is not var (status, refId))
                return "eSewa couldn't be reached to confirm the payment. We'll check again shortly.";

            if (status == "COMPLETE")
                return await PaymentRecorder.ApplyVerifiedAsync(db, company, "eSewa", $"{refId} / {transactionId}", AmountOf(transactionId), recordedBy);
            if (status is "PENDING" or "AMBIGUOUS")
                return "eSewa is still processing the payment. It will show here as soon as it's confirmed.";

            // NOT_FOUND (never paid), CANCELED, refunds: nothing was paid.
            company.PendingEsewaId = null;
            db.AllowWhileReadOnly = true;
            await db.SaveChangesAsync();
            return status == "CANCELED" || status == "NOT_FOUND" ? "The eSewa payment wasn't completed. Nothing was charged." : $"The eSewa payment didn't go through ({status}). Nothing was recorded.";
        }
    }
}
