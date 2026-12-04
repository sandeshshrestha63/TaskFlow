using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels
{
    public class TaskStatusDataVM
    {
        public int Id { get; set; }
        [Required]
        [Display(Name = "Status name")]
        public string Name { get; set; }

        [Display(Name = "Display order")]
        public int DisplayOrder { get; set; }

        [Display(Name = "Active")]
        public bool IsActive { get; set; } = true;        
        public bool IsDefault { get; set; }
        public string ColorCode { get; set; } = "#7b766d";
    }
}
