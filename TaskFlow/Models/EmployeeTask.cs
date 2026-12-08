using System.ComponentModel.DataAnnotations;
using TaskFlow.Helpers;

namespace TaskFlow.Models
{
    public class EmployeeTask
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(250)]
        public string Title { get; set; }

        public string Description { get; set; }

        public int CompanyId { get; set; }
        public int? ProjectId { get; set; }

        public int? SprintId { get; set; }

        public int CreatedByEmployeeId { get; set; }

        public int? AssignedToEmployeeId { get; set; }

        public int EmployeeTaskStatusId { get; set; }

        public int EmployeeTaskPriorityId { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? DueDate { get; set; }

        public DateTime? CompletedDate { get; set; }

        public decimal? EstimatedHours { get; set; }

        public decimal? ActualHours { get; set; }
        // Agile estimate (points) and work left in hours; RemainingHours counts only while the task is not completed.
        public int? StoryPoints { get; set; }
        public decimal? RemainingHours { get; set; }

        // Optional parent: a task can be broken into sub-tasks (same company, no loops).
        public int? ParentTaskId { get; set; }
        // Position in the project backlog (lower = higher up). 0 for all until someone reorders.
        public int BacklogOrder { get; set; }

        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }

        // Comes back when completed (see TaskService.RepeatAsync). Only the latest task of a series repeats.
        public TaskFlow.Helpers.Repeat Repeat { get; set; }
        public EmployeeTask? ParentTask { get; set; }
        public ICollection<EmployeeTask> SubTasks { get; set; } = new List<EmployeeTask>();

        // Stored as ",frontend,urgent," (lowercase, wrapped in commas) so a filter matches whole labels: Labels.Contains(",urgent,").
        [MaxLength(400)]
        public string? Labels { get; set; }

        // Checklist steps as JSON (see ChecklistItem); null when there are none.
        public string? Checklist { get; set; }

        // Values of the company's custom task fields as JSON {"fieldId": "value"} (see TaskField); null when none are filled.
        [MaxLength(4000)]
        public string? FieldValues { get; set; }

        // The tasks this one waits on; it counts as blocked while any of them isn't completed.
        public ICollection<TaskDependency> BlockedBy { get; set; } = new List<TaskDependency>();

        public DateTime CreatedDate { get; set; }

        public DateTime? UpdatedDate { get; set; }

        public bool IsDeleted { get; set; }

        // Navigation

        public Company Company { get; set; }

        public virtual Sprint? Sprint { get; set; }

        public Employee CreatedByEmployee { get; set; }

        public Employee AssignedToEmployee { get; set; }

        public EmployeeTaskStatus EmployeeTaskStatus { get; set; }

        public EmployeeTaskPriority EmployeeTaskPriority { get; set; }

        public ICollection<TaskComment> Comments { get; set; } = new List<TaskComment>();
        public ICollection<TaskActivity> Activities { get; set; } = new List<TaskActivity>();
        public ICollection<EmployeeTaskAttachment> Attachments { get; set; } = new List<EmployeeTaskAttachment>();

        // "Frontend, Urgent ,urgent" → ",frontend,urgent,". Up to 10 labels of up to 30 characters; null when empty.
        public static string? NormalizeLabels(string? input)
        {
            var labels = (input ?? "").Split(',')
                .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim().ToLowerInvariant(), @"\s+", " "))
                .Where(l => l.Length > 0)
                .Select(l => l.Length > 30 ? l[..30].TrimEnd() : l)
                .Distinct().Take(10).ToList();
            return labels.Count == 0 ? null : "," + string.Join(",", labels) + ",";
        }

        public static string[] LabelList(string? labels) => (labels ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
    }

    // One checklist step, stored in EmployeeTask.Checklist as JSON.
    public record ChecklistItem(string Text, bool Done)
    {
        public static List<ChecklistItem> Parse(string? json) =>
            string.IsNullOrEmpty(json) ? new() : System.Text.Json.JsonSerializer.Deserialize<List<ChecklistItem>>(json) ?? new();

        public static string? Serialize(List<ChecklistItem> items) =>
            items.Count == 0 ? null : System.Text.Json.JsonSerializer.Serialize(items);
    }
}
