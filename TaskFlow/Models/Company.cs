namespace TaskFlow.Models
{
    public class Company
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string? Address { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        // PAN or VAT registration number, printed on invoices and receipts.
        [System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string? TaxNumber { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Non-working days for sprint capacity, e.g. "Saturday,Sunday". Set by the company Admin in Company Settings.
        public string WeekendDays { get; set; } = "Saturday,Sunday";

        // Parsed WeekendDays (get-only, so EF does not map it).
        public IEnumerable<DayOfWeek> Weekend =>
            WeekendDays.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<DayOfWeek>);

        // IANA time zone id (works on Windows and Linux). Decides "today", "overdue" and reminder timing.
        public string TimeZoneId { get; set; } = "Asia/Kathmandu";

        // Optional address of its own: "lumbini" → lumbini.<App:BaseDomain> (lumbini.localhost when developing).
        // On that address only this company's users can sign in. Set by the SuperAdmin; unique when set.
        public string? Subdomain { get; set; }

        // HttpContext.Items key for the company whose address the request came in on (set in Program.cs).
        public const string HostItemKey = "tf-host-company";

        // Logo file name under <storage root>/companies/{Id}/; a new name per upload, so the ?v= in the URL never serves a stale image.
        public string? LogoFile { get; set; }
        public static string LogoUrl(int companyId, string logoFile) => $"/Home/CompanyLogo/{companyId}?v={logoFile}";
        public static string LogoFolder(string storageRoot, int companyId) => Path.Combine(storageRoot, "companies", companyId.ToString());

        // Full link to the company's own address, e.g. https://lumbini.localhost:5258 (scheme and port as the current request).
        public string? WebAddress(string scheme, string baseDomain, int? port) =>
            Subdomain == null ? null : $"{scheme}://{Subdomain}.{baseDomain}{(port is int p ? ":" + p : "")}";

        // Site address for emails sent without a web request (reminders, weekly summary): App:PublicUrl, on this company's
        // own address when it has one. Null when App:PublicUrl isn't set.
        public string? SiteOrigin(string? publicUrl, string? baseDomain) =>
            Uri.TryCreate(publicUrl, UriKind.Absolute, out var site)
                ? WebAddress(site.Scheme, baseDomain ?? "localhost", site.IsDefaultPort ? null : site.Port) ?? site.GetLeftPart(UriPartial.Authority)
                : null;

        // Monday (company-local date) the weekly summary email last went out; it goes once a week.
        public DateTime? LastWeeklySummary { get; set; }

        // ---- Subscription (Companies → Billing). No plan = unlimited and never expires (companies from before billing). ----
        public int? PlanId { get; set; }
        public SubscriptionPlan? Plan { get; set; }
        // A deal for this company only: overrides the plan's limits (null = use the plan's).
        public int? CustomMaxPeople { get; set; }
        public int? CustomMaxProjects { get; set; }
        public TaskFlow.Helpers.BillingCycle BillingCycle { get; set; }
        // Company-local dates. Paid until wins over the trial once there is a payment.
        public DateTime? TrialEndsOn { get; set; }
        public DateTime? PaidUntil { get; set; }
        // The end date the last reminder email was about, so each date is reminded once.
        public DateTime? LastBillingReminder { get; set; }

        public const int TrialDays = 14;
        public const int GraceDays = 7;

        // People and projects allowed (null = unlimited): this company's own deal, else its plan's.
        public (int? People, int? Projects) Limits() => (CustomMaxPeople ?? Plan?.MaxPeople, CustomMaxProjects ?? Plan?.MaxProjects);

        // Why one more person (or project) isn't allowed, or null when it fits. `current` = how many there are now.
        public static string? PlanRefusal(int? limit, string planName, bool person, int current) =>
            limit is int max && current >= max
                ? $"Your plan ({planName}) allows {max} {(person ? "active people" : "projects")}, and you have {current}. "
                  + (person ? "Deactivate someone, or move to a bigger plan on the Billing page (Change plan)." : "Archive a project, or move to a bigger plan on the Billing page (Change plan).")
                : null;

        // Why the company admin can't move the company to `plan` themselves (Billing → Change plan), or null when they can.
        // people/projects = in use now. Unbilled companies and own deals (custom limits) go through the SuperAdmin.
        public string? PlanChangeRefusal(SubscriptionPlan plan, int people, int projects) =>
            PlanId == null ? "Your company isn't billed for a plan; ask TaskFlow to change it."
            : CustomMaxPeople != null || CustomMaxProjects != null ? "Your company has its own deal; ask TaskFlow to change it."
            : PendingKhaltiPidx != null || PendingEsewaId != null ? "A payment you started is still being checked. Try again once it shows on this page."
            : !plan.IsActive ? "That plan isn't offered any more."
            : plan.MaxPeople is int p && people > p ? $"{plan.Name} allows {p} active {(p == 1 ? "person" : "people")} and you have {people}. Deactivate some people first."
            : plan.MaxProjects is int q && projects > q ? $"{plan.Name} allows {q} {(q == 1 ? "project" : "projects")} and you have {projects}. Archive some projects first."
            : null;

        // Where the subscription stands on `today` (company-local), and the date that matters for that state:
        // trial/paid end, the end of the grace days when overdue, or when it ran out.
        public (TaskFlow.Helpers.BillingState State, DateTime? Date) Billing(DateTime today)
        {
            var end = PaidUntil ?? TrialEndsOn;
            if (end is not DateTime until)
                return (TaskFlow.Helpers.BillingState.None, null);
            if (today.Date <= until.Date)
                return (PaidUntil != null ? TaskFlow.Helpers.BillingState.Active : TaskFlow.Helpers.BillingState.Trial, until.Date);
            if (today.Date <= until.Date.AddDays(GraceDays))
                return (TaskFlow.Helpers.BillingState.Overdue, until.Date.AddDays(GraceDays));
            return (TaskFlow.Helpers.BillingState.Expired, until.Date);
        }

        // A Khalti payment started but not yet confirmed (its pidx). Checked on the person's return, on the Billing page and hourly.
        [System.ComponentModel.DataAnnotations.MaxLength(60)]
        public string? PendingKhaltiPidx { get; set; }

        // An eSewa payment started but not yet confirmed (our transaction id for it). Checked like PendingKhaltiPidx.
        [System.ComponentModel.DataAnnotations.MaxLength(60)]
        public string? PendingEsewaId { get; set; }

        // A payment received (by hand or through Khalti): covers the next period and moves "paid until" forward.
        // The caller adds the returned payment and the audit entry (PaymentAuditText) and saves.
        public Payment RecordPayment(decimal amount, string currency, DateTime paidOn, string method, string? reference, string recordedBy)
        {
            var (from, to) = NextPeriod(paidOn);
            PaidUntil = to;
            return new Payment
            {
                CompanyId = Id, Amount = amount, Currency = currency, PaidOn = paidOn.Date, Method = method, Reference = reference,
                PeriodFrom = from, PeriodTo = to, PlanName = Plan?.Name ?? "", RecordedBy = recordedBy, CreatedDate = DateTime.UtcNow
            };
        }

        // What one billing period costs on the plan (0 without a plan).
        public decimal Price => Plan == null ? 0 : BillingCycle == TaskFlow.Helpers.BillingCycle.Yearly ? Plan.PriceYearly : Plan.PriceMonthly;

        // The billing timeline entry for a payment.
        public static string PaymentAuditText(Payment p) =>
            $"Billing: Payment of {p.Currency} {p.Amount:#,0.##} received ({p.Method}) for {p.PeriodFrom:dd MMM yyyy} – {p.PeriodTo:dd MMM yyyy}; paid until {p.PeriodTo:dd MMM yyyy}";

        // The period a payment made on `paidOn` covers: straight after the current paid period when it's still running or
        // within the grace days (late payers don't skip the days they used); otherwise from the payment day.
        public (DateTime From, DateTime To) NextPeriod(DateTime paidOn)
        {
            var from = PaidUntil is DateTime paid && paidOn.Date <= paid.Date.AddDays(GraceDays) ? paid.Date.AddDays(1) : paidOn.Date;
            return (from, from.AddMonths(BillingCycle == TaskFlow.Helpers.BillingCycle.Yearly ? 12 : 1).AddDays(-1));
        }

        // The company admin hid the "Getting started" checklist on their dashboard.
        public bool OnboardingDismissed { get; set; }

        // Absolute link for an email to this company's people: on its own address when it has one, else on the address the request came in on.
        public static string EmailLink(Company? company, HttpRequest request, string? baseDomain, string path) =>
            (company?.WebAddress(request.Scheme, baseDomain ?? "localhost", request.Host.Port) ?? $"{request.Scheme}://{request.Host}") + path;

        private static readonly string[] ReservedSubdomains = { "www", "app", "api", "admin", "mail", "login", "static", "localhost" };

        // 1-30 characters: lowercase letters, digits and dashes, not starting or ending with a dash.
        public static bool IsValidSubdomain(string subdomain) =>
            System.Text.RegularExpressions.Regex.IsMatch(subdomain, "^[a-z0-9](?:[a-z0-9-]{0,28}[a-z0-9])?$")
            && !ReservedSubdomains.Contains(subdomain);

        // "lumbini.localhost" with base domain "localhost" → "lumbini". The base domain itself, other domains and
        // deeper names (a.b.localhost) → null, i.e. the main address.
        public static string? SubdomainFromHost(string host, string baseDomain)
        {
            host = host.ToLowerInvariant();
            var suffix = "." + baseDomain.ToLowerInvariant();
            if (!host.EndsWith(suffix))
                return null;
            var sub = host[..^suffix.Length];
            return sub.Length > 0 && !sub.Contains('.') ? sub : null;
        }

        // Unknown or empty ids fall back to UTC instead of failing.
        // "Today" in this company's own time zone (billing dates are company-local).
        public DateTime LocalToday(DateTime utcNow) => TimeZoneInfo.ConvertTimeFromUtc(utcNow, FindTimeZone(TimeZoneId)).Date;

        public static TimeZoneInfo FindTimeZone(string? id)
        {
            try { return string.IsNullOrWhiteSpace(id) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
        }

        public ICollection<Employee> Employees { get; set; } = new List<Employee>();
        public ICollection<ApplicationUser>? Users { get; set; }
    }
}
