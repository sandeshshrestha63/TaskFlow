namespace TaskFlow.DTOs.Project
{
    public class ProjectBacklogResponse
    {
        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public List<ProjectBacklogTaskResponse> Tasks { get; set; } = new();

        public List<SprintSelectionResponse> AvailableSprints { get; set; } = new();
    }


    public class ProjectBacklogTaskResponse
    {
        // Tree position in the backlog (ProjectService.AsTree).
        public TaskFlow.Helpers.WorkItemType WorkItemType { get; set; }
        public int Depth { get; set; }
        public bool CanMoveUp { get; set; }
        public bool CanMoveDown { get; set; }

        public int Id { get; set; }

        public string Title { get; set; } = string.Empty;

        public string? Description { get; set; }


        public int TaskStatusId { get; set; }

        public string StatusName { get; set; } = string.Empty;


        public int PriorityId { get; set; }

        public string PriorityName { get; set; } = string.Empty;


        public int? AssignedEmployeeId { get; set; }

        public string AssignedEmployeeName { get; set; } = string.Empty;


        public DateTime? DueDate { get; set; }


        public DateTime CreatedAt { get; set; }
    }

    public class SprintSelectionResponse
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;
    }
}
