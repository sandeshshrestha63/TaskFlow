namespace TaskFlow.ViewModels
{
    public class EmployeeTaskListVM
    {
        public long Id { get; set; }

        public string Title { get; set; }

        public string AssignedTo { get; set; }

        public string Priority { get; set; }

        public string Status { get; set; }

        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }

        public DateTime? DueDate { get; set; }

        public DateTime CreatedDate { get; set; }

        // Set by the query: due before the company's today and not completed.
        public bool IsOverDue { get; set; }

        public string? Labels { get; set; }
        // Waits on a task that isn't completed yet (on the task page: that linked task isn't completed).
        public bool IsBlocked { get; set; }
        public string? WaitingOn { get; set; }   // "API (In progress), ..." for the tooltip
        public TaskFlow.Helpers.Repeat Repeat { get; set; }
    }
    public class TaskIndexVM
    {
        public string? SearchText { get; set; }

        public int? EmployeeId { get; set; }

        public int? StatusId { get; set; }

        public int? PriorityId { get; set; }
        public int? ProjectId { get; set; }
        public TaskFlow.Helpers.WorkItemType? WorkItemType { get; set; }
        public string? Label { get; set; }
        public bool Blocked { get; set; }
        public string? DashboardFilter { get; set; }

        public string? DashboardFilterDescription { get; set; }

        public List<EmployeeTaskListVM> Tasks { get; set; }
        public int Page { get; set; } = 1;
        public int TotalPages { get; set; } = 1;
    }
}
