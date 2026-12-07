namespace TaskFlow.Models
{
    // Someone following a task: they get its updates (status, comments, due date, priority) like its creator does.
    public class TaskWatcher
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }

        public int TaskId { get; set; }
        public int EmployeeId { get; set; }

        public EmployeeTask Task { get; set; } = null!;
        public Employee Employee { get; set; } = null!;
    }
}
