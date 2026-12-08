using TaskFlow.Helpers;
using TaskFlow.Models;

namespace TaskFlow.ViewModels.Project
{
    // Project roadmap: Epics and their Features as bars from start to due date, plus milestones.
    public class RoadmapVM
    {
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = "";
        public DateTime From { get; set; }   // first day shown
        public DateTime To { get; set; }     // last day shown
        public DateTime Today { get; set; }
        public List<RoadmapRow> Rows { get; set; } = new();
        public List<Milestone> Milestones { get; set; } = new();

        // Position of a day on the timeline, 0-100 %.
        public double Pct(DateTime day) => Math.Clamp((day.Date - From).TotalDays / ((To - From).TotalDays + 1) * 100, 0, 100);
    }

    // Due = null: no due date set (drawn to today, faded). Late = past due and not done.
    public record RoadmapRow(int Id, string Title, WorkItemType Type, bool IsChild, DateTime Start, DateTime? Due, int Done, int Total, bool IsDone, bool Late);
}
