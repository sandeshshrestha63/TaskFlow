using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels
{
    public class TaskPriorityDataVM
    {
        public int Id { get; set; }
        [Required]
        [Display(Name = "Priority name")]
        public string Name { get; set; }

        [Display(Name = "Display order")]
        public int DisplayOrder { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;
        public bool IsDefault { get; set; }
        public string ColorCode { get; set; } = "#7b766d";
    }
}
