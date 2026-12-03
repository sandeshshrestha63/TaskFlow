namespace TaskFlow.Models
{
    public class Company
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string? Address { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Non-working days for sprint capacity, e.g. "Saturday,Sunday". Set by the company Admin in Company Settings.
        public string WeekendDays { get; set; } = "Saturday,Sunday";

        // Parsed WeekendDays (get-only, so EF does not map it).
        public IEnumerable<DayOfWeek> Weekend =>
            WeekendDays.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<DayOfWeek>);

        public ICollection<Employee> Employees { get; set; } = new List<Employee>();
        public ICollection<ApplicationUser>? Users { get; set; }
    }
}
