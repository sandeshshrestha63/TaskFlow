namespace TaskFlow.Models
{
    public class Project
    {
        public int Id { get; set; }

        public int CompanyId { get; set; }
        public Company Company { get; set; }

        public string Name { get; set; }

        public string? Description { get; set; }

        public int ProjectStatusId { get; set; }
        public ProjectStatus ProjectStatus { get; set; }

        public int ProjectPriorityId { get; set; }
        public ProjectPriority ProjectPriority { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime? TargetEndDate { get; set; }

        // Key dates on the roadmap (JSON list of Milestone, sorted by date).
        public string? Milestones { get; set; }

        public int CreatedByEmployeeId { get; set; }
        public Employee CreatedByEmployee { get; set; }

        public DateTime CreatedDate { get; set; }

        public DateTime? UpdatedDate { get; set; }

        public bool IsDeleted { get; set; }
        public virtual ICollection<Sprint> Sprints { get; set; } = new List<Sprint>();
        public ICollection<ProjectMember> ProjectMembers { get; set; } = new List<ProjectMember>();
    }
}

namespace TaskFlow.Models
{
    // A key date of a project ("Beta release"), shown as a line on the roadmap.
    public record Milestone(string Name, DateTime Date)
    {
        public static List<Milestone> Parse(string? json) =>
            string.IsNullOrEmpty(json) ? new() : System.Text.Json.JsonSerializer.Deserialize<List<Milestone>>(json) ?? new();
    }
}
