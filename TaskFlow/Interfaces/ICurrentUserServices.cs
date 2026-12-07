namespace TaskFlow.Interfaces
{
    public interface ICurrentUserServices
    {
        string? UserId { get; }
        int CompanyId { get; }
        int EmployeeId { get; }
        string? FullName { get; }
        string? Email { get; }
        bool IsAuthenticated { get; }
        bool IsInRole(string role);
        // SuperAdmin has no company (CompanyId = 0) and sees all companies.
        bool IsSuperAdmin { get; }
        // SuperAdmin viewing one company read-only: company filter on, all writes refused.
        bool IsViewingAsCompany { get; }
        // The company's time zone (UTC when there is none, e.g. SuperAdmin) and the local date/time in it.
        TimeZoneInfo TimeZone { get; }
        DateTime Now { get; }
        DateTime Today { get; }
        // A stored UTC time shown in the company's time zone.
        DateTime Local(DateTime utc);
        // The company's subscription ran out (past the grace days): everything is read-only until it's paid.
        bool IsCompanyReadOnly { get; }
    }
}
