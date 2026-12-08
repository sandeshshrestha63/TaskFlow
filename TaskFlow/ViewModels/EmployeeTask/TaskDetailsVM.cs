using TaskFlow.Models;

namespace TaskFlow.ViewModels.EmployeeTask
{
    public class TaskDetailsVM
    {
        public long Id { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string AssignedTo { get; set; }
        public string CreatedBy { get; set; }
        public string Priority { get; set; }
        public string Status { get; set; }
        public DateTime? DueDate { get; set; }
        public decimal? EstimatedHours { get; set; }
        public decimal? ActualHours { get; set; }
        public int? StoryPoints { get; set; }
        public decimal? RemainingHours { get; set; }
        public int? ParentTaskId { get; set; }
        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }
        public string? ParentTaskTitle { get; set; }
        public List<TaskFlow.ViewModels.EmployeeTaskListVM> SubTasks { get; set; } = new();
        // Everything underneath, at every level (TaskService.RollupAsync).
        public int RollupDone { get; set; }
        public int RollupTotal { get; set; }
        public DateTime CreatedDate { get; set; }
        public DateTime? CompletedDate { get; set; }
        public string PriorityColor { get; set; }
        public string StatusColor { get; set; }

        public List<TaskCommentListVM> Comments { get; set; } = new();
        public TaskCommentVM NewComment { get; set; } = new();
        public UpdateTaskStatusVM StatusUpdate { get; set; } = new();
        public List<TaskActivityVM> Activities { get; set; } = new();
        public List<EmployeeTaskAttachment> Attachments { get; set; } = new();
        public string? Labels { get; set; }
        public TaskFlow.Helpers.Repeat Repeat { get; set; }
        public List<TaskFlow.Models.ChecklistItem> Checklist { get; set; } = new();
        // Custom field values as stored (TaskField.ParseValues); shown with the company's fields.
        public string? FieldValues { get; set; }
        // Tasks this one waits on, and tasks waiting on this one.
        public List<TaskFlow.ViewModels.EmployeeTaskListVM> BlockedBy { get; set; } = new();
        public List<TaskFlow.ViewModels.EmployeeTaskListVM> Blocking { get; set; } = new();
        // Open tasks of the same project this one could wait on (not itself, not already linked).
        public List<TaskFlow.ViewModels.EmployeeTaskListVM> BlockerChoices { get; set; } = new();
        // Watch button: whether I watch this task, and who does (names).
        // My timer: running on this task since (UTC), or null.
        public DateTime? MyTimerStartedUtc { get; set; }
        public bool IsWatching { get; set; }
        public List<string> Watchers { get; set; } = new();
    }
    public class TaskCommentListVM
    {
        public string EmployeeName { get; set; }
        public string Comment { get; set; }
        public DateTime CreatedDate { get; set; }
    }
    public class UpdateTaskStatusVM
    {
        public long TaskId { get; set; }
        public int StatusId { get; set; }
    }
    public class TaskActivityVM
    {
        public string EmployeeName { get; set; }

        public string ActivityType { get; set; }

        public string Description { get; set; }

        public DateTime CreatedDate { get; set; }
    }
}
