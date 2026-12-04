namespace TaskFlow.Models
{
    // One entry in a company's audit log: permission changes and other admin actions (BaseController.Audit).
    // TargetUserId = the person it was done to; null = the company itself.
    public class PermissionChangeLog
    {
        public int Id { get; set; }
        public int CompanyId { get; set; }
        public string? TargetUserId { get; set; }
        public string ChangedBy { get; set; } = string.Empty;
        public string Change { get; set; } = string.Empty;
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    }
}
