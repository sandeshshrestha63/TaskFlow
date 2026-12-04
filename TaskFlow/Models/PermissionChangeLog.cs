namespace TaskFlow.Models
{
    // One saved change on a Permissions screen. TargetUserId = null: the company's own feature set.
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
