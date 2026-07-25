using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels.Sprint
{
    public class SprintPlanningVM
    {
        [Required]
        public int SprintId { get; set; }

        public string SprintName { get; set; } = string.Empty;

        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public List<SprintPlanningTaskVM> AvailableTasks { get; set; } = new();
    }
}
