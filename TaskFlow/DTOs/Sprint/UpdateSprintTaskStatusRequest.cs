namespace TaskFlow.DTOs.Sprint
{
    public class UpdateSprintTaskStatusRequest
    {
        public int TaskId { get; set; }

        public int SprintId { get; set; }

        public int StatusId { get; set; }
    }
}