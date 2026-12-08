using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Models
{
    // Days off for one person, From to To inclusive (company-local dates). Shown on the calendar; taken out of sprint capacity.
    public class Leave
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
        public DateTime FromDate { get; set; }
        public DateTime ToDate { get; set; }
        [MaxLength(200)]
        public string? Note { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        public bool Covers(DateTime day) => FromDate <= day.Date && day.Date <= ToDate;
    }
}
