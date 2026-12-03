namespace TaskFlow.Models
{
    // Role = CompanyAdmin: what the company may use (set by the SuperAdmin).
    // Role = Employee: what its Employees may use (set by the company Admin), limited to the company's set.
    public class RolePermission
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }
        public string Role { get; set; } = string.Empty;
        public string Permission { get; set; } = string.Empty;
    }
}
