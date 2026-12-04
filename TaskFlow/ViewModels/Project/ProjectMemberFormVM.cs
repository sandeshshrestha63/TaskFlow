using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace TaskFlow.ViewModels.Project
{
    public class ProjectMemberFormVM
    {
        public int ProjectMemberId { get; set; }

        public int ProjectId { get; set; }

        public string ProjectName { get; set; } = string.Empty;

        public string EmployeeName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please select an employee.")]
        [Display(Name = "Employee")]
        public int? EmployeeId { get; set; }

        [Required(ErrorMessage = "Please select a Project Role.")]
        [Display(Name = "Project role")]
        public int? ProjectRoleId { get; set; }

        [Display(Name = "Daily capacity (hours)")]
        public decimal DailyCapacityHours { get; set; }

        [Display(Name = "Allocation (%)")]
        public int AllocationPercent { get; set; }

        [Display(Name = "Billable")]
        public bool IsBillable { get; set; } = true;

        [Display(Name = "Joined on")]
        public DateTime JoinedDate { get; set; } = DateTime.Today;

        public List<SelectListItem> Employees { get; set; } = new();

        public List<SelectListItem> ProjectRoles { get; set; } = new();
    }
}