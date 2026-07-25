using System.ComponentModel.DataAnnotations;

namespace TaskFlow.DTOs.Sprint
{
    public class AssignTasksToSprintRequest
    {
        [Required]
        public int SprintId { get; set; }

        [MinLength(1, ErrorMessage = "Please select at least one task.")]
        public List<int> TaskIds { get; set; } = new();
    }
}
