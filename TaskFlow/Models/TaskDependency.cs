namespace TaskFlow.Models
{
    // "Task waits on BlockedByTask": the task shows as blocked until BlockedByTask is completed.
    public class TaskDependency
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }

        public int TaskId { get; set; }
        public int BlockedByTaskId { get; set; }

        public EmployeeTask Task { get; set; } = null!;
        public EmployeeTask BlockedByTask { get; set; } = null!;
    }
}
