using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels.Sprint
{
    public class SprintCreateEditVM
    {
        public int Id { get; set; }

        [Required]
        public int ProjectId { get; set; }

        [Required]
        [Display(Name = "Sprint Name")]
        [StringLength(200)]
        public string Name { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Goal { get; set; }

        public string? Description { get; set; }

        [Required]
        [Display(Name = "Status")]
        public int SprintStatusId { get; set; }

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Start Date")]
        public DateTime StartDate { get; set; }

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "End Date")]
        public DateTime EndDate { get; set; }

        public IEnumerable<SelectListItem> SprintStatuses { get; set; }
            = Enumerable.Empty<SelectListItem>();
    }
}
