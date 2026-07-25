namespace TaskFlow.ViewModels.Project
{
    public class BulkAssignTasksVM
    {
        public int ProjectId { get; set; }

        public int SprintId { get; set; }

        public List<BulkAssignTaskItemVM> Tasks { get; set; } = new();
    }


    public class BulkAssignTaskItemVM
    {
        public int Id { get; set; }

        public bool IsSelected { get; set; }
    }
}