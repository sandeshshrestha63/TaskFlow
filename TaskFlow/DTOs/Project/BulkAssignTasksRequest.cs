namespace TaskFlow.DTOs.Sprint
{
    public class BulkAssignTasksRequest
    {
        public int ProjectId { get; set; }

        public int SprintId { get; set; }

        public List<int> TaskIds { get; set; } = new();
    }
}
