namespace TaskFlow.Models
{
    // One "Log time" entry. WorkDate is the company-local date it was logged on; used by the timesheet.
    public class TimeEntry
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }
        public int EmployeeTaskId { get; set; }
        public int EmployeeId { get; set; }
        public decimal Hours { get; set; }
        public DateTime WorkDate { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    }
}
