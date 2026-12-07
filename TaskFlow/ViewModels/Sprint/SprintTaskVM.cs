namespace TaskFlow.ViewModels.Sprint
{
    public class SprintTaskVM
    {
        public int Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string StatusName { get; set; } = string.Empty;

        public string PriorityName { get; set; } = string.Empty;

        public string? AssignedTo { get; set; }

        public DateTime? DueDate { get; set; }

        public bool IsCompleted { get; set; }

        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }

        public int? StoryPoints { get; set; }

        public decimal? RemainingHours { get; set; }

        public string? Labels { get; set; }
        public string? Checklist { get; set; }   // JSON, see ChecklistItem
        public bool IsBlocked => WaitingOn != null;
        public string? WaitingOn { get; set; }   // "API (In progress), ..." (TaskService.WaitingOnAsync)
    }
}
