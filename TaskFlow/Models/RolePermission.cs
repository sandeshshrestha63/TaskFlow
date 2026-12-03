namespace TaskFlow.Models
{
    // Role = CompanyAdmin, UserId = null: what the company may use (set by the SuperAdmin).
    // Role = Employee, UserId = the employee: what that one Employee may use (set by the company Admin),
    // always limited to the company's set.
    public class RolePermission
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }
        public string Role { get; set; } = string.Empty;
        public string? UserId { get; set; }
        public string Permission { get; set; } = string.Empty;
    }
}
