using Microsoft.AspNetCore.Identity;

namespace TaskFlow.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string? FullName { get; set; }
        // "light", "dark" or "system"; null = not chosen yet (the browser's own choice applies).
        public string? Theme { get; set; }
        public int? CompanyId { get; set; }
        // SuperAdmin only: the company being viewed read-only ("View as"), null when not viewing.
        public int? ViewAsCompanyId { get; set; }
        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Last time this person signed in (any way: password, two-factor, Google). For the SuperAdmin's Usage page.
        public DateTime? LastSignInUtc { get; set; }
        public Company? Company { get; set; }
    }
}
