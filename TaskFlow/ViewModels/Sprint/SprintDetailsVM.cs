namespace TaskFlow.ViewModels.Sprint
{
    public class SprintDetailsVM
    {
        public int Id { get; set; }

        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Goal { get; set; }
        // Retrospective notes (Sprint.RetroWentWell / RetroToImprove / RetroActions).
        public string? RetroWentWell { get; set; }
        public string? RetroToImprove { get; set; }
        public string? RetroActions { get; set; }

        public string? Description { get; set; }

        public DateTime StartDate { get; set; }

        public DateTime EndDate { get; set; }

        public bool IsCompleted { get; set; }

        public DateTime? CompletedDate { get; set; }

        public int SprintStatusId { get; set; }

        public string SprintStatusName { get; set; } = string.Empty;

        public string BadgeColor { get; set; } = string.Empty;

        public int TotalTasks { get; set; }

        public int CompletedTasks { get; set; }

        public int RemainingTasks { get; set; }

        public bool IsOverdue { get; set; }

        public int TodoTasks { get; set; }

        public int InProgressTasks { get; set; }

        public int OverdueTasks { get; set; }

        public int ReviewTasks { get; set; }

        public int BlockedTasks { get; set; }

        public int ProgressPercentage { get; set; }

        public int TotalStoryPoints { get; set; }

        public int CompletedStoryPoints { get; set; }

        public decimal RemainingHours { get; set; }

        public int WorkingDaysLeft { get; set; }

        // Burndown: remaining work at the end of each sprint day so far (points, or tasks when no points are set).
        public List<decimal> Burndown { get; set; } = new();
        public decimal BurndownTotal { get; set; }
        public string BurndownUnit { get; set; } = "tasks";

        public List<TaskFlow.DTOs.Sprint.MemberCapacity> Capacity { get; set; } = new();

        public int TeamMembers { get; set; }

        public int TotalDays { get; set; }

        public int DaysElapsed { get; set; }

        public int DaysRemaining { get; set; }

        public decimal CompletionPercentage { get; set; }
        public List<SprintTaskVM> Tasks { get; set; } = new();
    }
}
