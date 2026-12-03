namespace TaskFlow.DTOs.Sprint
{
    public class UpdateTaskStatusResponse
    {
        public bool Success { get; set; }

        public string Message { get; set; } = string.Empty;

        public int CompletedTasks { get; set; }

        public int RemainingTasks { get; set; }

        public int TotalTasks { get; set; }

        public int ProgressPercentage { get; set; }

        public int CompletedStoryPoints { get; set; }

        public decimal RemainingHours { get; set; }
    }
}