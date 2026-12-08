namespace TaskFlow.Models
{
    public class Employee
    {
        public int Id { get; set; }

        public string FirstName { get; set; }

        public string LastName { get; set; }

        public string Email { get; set; }

        public int CompanyId { get; set; }

        public Company Company { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // The employee can turn off email copies of their notifications (Notifications page).
        public bool EmailNotifications { get; set; } = true;

        // A running timer (task page Start/Stop): which task and since when (UTC). One per person; null when none is running.
        public int? TimerTaskId { get; set; }
        public DateTime? TimerStartedUtc { get; set; }
        public string? ApplicationUserId { get; set; }

        // The person's saved task list filters (JSON list of SavedFilter), shown in the sidebar under Tasks.
        public string? SavedFilters { get; set; }

        public ApplicationUser? ApplicationUser { get; set; }

        public ICollection<EmployeeTask> AssignedTasks { get; set; } = new List<EmployeeTask>();

        public ICollection<EmployeeTask> CreatedTasks { get; set; } = new List<EmployeeTask>();
        public ICollection<ProjectMember> ProjectMembers { get; set; } = new List<ProjectMember>();
    }
}

namespace TaskFlow.Models
{
    // A named Tasks list filter: Query is the list's query string, e.g. "statusId=2&label=bug".
    public record SavedFilter(string Name, string Query)
    {
        // The filter part of a Tasks list query string: no page number, no empty fields. Also used to match the current list.
        public static string Clean(IEnumerable<KeyValuePair<string, Microsoft.Extensions.Primitives.StringValues>> query) =>
            string.Join("&", query.Where(p => p.Key != "page")
                .SelectMany(p => p.Value.Where(v => !string.IsNullOrEmpty(v)).Select(v => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(v!))));

        public static List<SavedFilter> Parse(string? json) =>
            string.IsNullOrEmpty(json) ? new() : System.Text.Json.JsonSerializer.Deserialize<List<SavedFilter>>(json) ?? new();
    }
}
