using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels
{
    public class EmployeeTaskDataVM
    {
        public long Id { get; set; }

        [Required]
        [StringLength(250)]

        [Display(Name = "Task Title")]
        public string Title { get; set; }
        public string? Description { get; set; }

        [Required]
        [Display(Name = "Assign To")]
        public int AssignedToEmployeeId { get; set; }

        [Required]
        [Display(Name = "Priority")]
        public int EmployeeTaskPriorityId { get; set; }

        [Display(Name = "Due Date")]
        public DateTime? DueDate { get; set; }

        [Display(Name = "Estimated Hours")]
        public decimal? EstimatedHours { get; set; }

        [Display(Name = "Story Points")]
        [Range(0, 100)]
        public int? StoryPoints { get; set; }

        [Display(Name = "Remaining Hours")]
        [Range(0, 10000)]
        public decimal? RemainingHours { get; set; }

        public int? ProjectId { get; set; }

        public int? SprintId { get; set; }

        [Display(Name = "Parent Task")]
        public int? ParentTaskId { get; set; }

        [Display(Name = "Type")]
        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }

        // Comma-separated, e.g. "frontend, urgent" (EmployeeTask.NormalizeLabels tidies it).
        [StringLength(400)]
        public string? Labels { get; set; }

        [Display(Name = "Repeats")]
        public TaskFlow.Helpers.Repeat Repeat { get; set; }

        // Custom task fields by field Id (form names "Fields[3]"); checked by TaskField.Values.
        public Dictionary<string, string?> Fields { get; set; } = new();

        public string? ReturnUrl { get; set; }
    }
}
