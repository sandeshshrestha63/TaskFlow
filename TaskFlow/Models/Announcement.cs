using System.ComponentModel.DataAnnotations;

namespace TaskFlow.Models
{
    // A message from the SuperAdmin (maintenance, a new feature) shown as a banner to everyone in all companies, or in one.
    // Not a company table: ForCompanyId (null = all) only picks who sees it, so it has no company filter.
    public class Announcement
    {
        public int Id { get; set; }
        [Required, MaxLength(500)]
        public string Message { get; set; } = "";
        public bool IsWarning { get; set; }
        public int? ForCompanyId { get; set; }
        // UTC. Shown from StartsUtc until EndsUtc (no end = until ended by hand).
        public DateTime StartsUtc { get; set; }
        public DateTime? EndsUtc { get; set; }
        [MaxLength(100)]
        public string CreatedBy { get; set; } = "";
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        public bool IsShowing(DateTime utcNow) => StartsUtc <= utcNow && (EndsUtc == null || EndsUtc > utcNow);
    }
}
