using Microsoft.AspNetCore.Identity;

namespace TaskFlow.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string? FullName { get; set; }
        public int? CompanyId { get; set; }
        // SuperAdmin only: the company being viewed read-only ("View as"), null when not viewing.
        public int? ViewAsCompanyId { get; set; }
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public Company? Company { get; set; }
    }
}
