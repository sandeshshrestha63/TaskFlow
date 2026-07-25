namespace TaskFlow.DTOs.Sprint
{
    public class SprintPlanningResponse
    {
        public int SprintId { get; set; }

        public string SprintName { get; set; } = string.Empty;

        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public List<SprintPlanningTaskResponse> AvailableTasks { get; set; } = new();
    }
}
