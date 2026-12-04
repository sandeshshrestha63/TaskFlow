namespace TaskFlow.ViewModels.Project
{
    public class ProjectBacklogVM
    {
        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public List<ProjectBacklogTaskVM> Tasks { get; set; } = new();

        public List<SprintSelectionVM> AvailableSprints { get; set; } = new();
    }


    public class ProjectBacklogTaskVM
    {
        // Tree position in the backlog (ProjectService.AsTree).
        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }
        public int Depth { get; set; }
        public bool CanMoveUp { get; set; }
        public bool CanMoveDown { get; set; }

        public int Id { get; set; }

        public bool IsSelected { get; set; }

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string StatusName { get; set; } = string.Empty;

        public string PriorityName { get; set; } = string.Empty;

        public string AssignedEmployeeName { get; set; } = string.Empty;

        public DateTime? DueDate { get; set; }
    }

    public class SprintSelectionVM
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}