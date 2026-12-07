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

        public ApplicationUser? ApplicationUser { get; set; }

        public ICollection<EmployeeTask> AssignedTasks { get; set; } = new List<EmployeeTask>();

        public ICollection<EmployeeTask> CreatedTasks { get; set; } = new List<EmployeeTask>();
        public ICollection<ProjectMember> ProjectMembers { get; set; } = new List<ProjectMember>();
    }
}
