namespace TaskFlow.Models
{
    public class ErrorViewModel
    {
        public string? RequestId { get; set; }

        // Set only for blocked actions (company checks, read-only "View as"); their messages are written for users.
        public string? Message { get; set; }

        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
