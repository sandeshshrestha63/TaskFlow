namespace TaskFlow.ViewModels.Dashboard
{
    // Reports page (Dashboard/Reports): the last N weeks, company-local, optionally one project. Weeks start on Monday.
    public class ReportsVM
    {
        public int Weeks { get; set; }
        public int? ProjectId { get; set; }
        public List<DateTime> WeekStarts { get; set; } = new();

        // Tasks completed per person per week (Done[i] = week i), busiest first.
        public List<(string Person, int[] Done)> DonePerPerson { get; set; } = new();

        // Hours logged per project in the range, with who logged them; "No project" for tasks without one.
        public List<(string Project, decimal Hours, List<(string Person, decimal Hours)> People)> HoursPerProject { get; set; } = new();

        // Days from created to completed, for tasks completed in the range: overall and per work item type.
        public double? AverageDaysToDone { get; set; }
        public List<(string Type, double Days, int Count)> DaysToDoneByType { get; set; } = new();

        // Open tasks that were past their due date at the end of each week.
        public int[] OverdueAtWeekEnd { get; set; } = Array.Empty<int>();
    }
}
