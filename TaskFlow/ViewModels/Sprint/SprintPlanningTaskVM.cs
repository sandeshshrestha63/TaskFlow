namespace TaskFlow.ViewModels.Sprint
{
    public class SprintPlanningTaskVM
    {
        public int TaskId { get; set; }

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string StatusName { get; set; } = string.Empty;

        public string PriorityName { get; set; } = string.Empty;

        public string? AssignedEmployeeName { get; set; }

        public DateTime? DueDate { get; set; }

        public bool IsSelected { get; set; }
    }
}
