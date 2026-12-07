namespace TaskFlow.Helpers
{
    public class EnumValues
    {
    }
    // Kind of work item, Azure Boards style. Stored as an int; 0 = Task (the default for existing tasks).
    public enum WorkItemType
    {
        Task = 0,
        Bug = 1,
        Story = 2,
        Feature = 3,
        Epic = 4
    }

    public enum BillingCycle { Monthly = 0, Yearly = 1 }

    // Where a company's subscription stands (Company.Billing). None = not billed (no trial, nothing paid): never expires.
    // Overdue = past its date but within the grace days; Expired = past the grace days: the company is read-only.
    public enum BillingState { None, Trial, Active, Overdue, Expired }

    // How often a task comes back: when it's completed, the next one is created (TaskService.RepeatAsync). 0 = doesn't repeat.
    public enum Repeat
    {
        [System.ComponentModel.DataAnnotations.Display(Name = "Doesn't repeat")] None = 0,
        [System.ComponentModel.DataAnnotations.Display(Name = "Every working day")] Daily = 1,
        [System.ComponentModel.DataAnnotations.Display(Name = "Every week")] Weekly = 2,
        [System.ComponentModel.DataAnnotations.Display(Name = "Every 2 weeks")] Fortnightly = 3,
        [System.ComponentModel.DataAnnotations.Display(Name = "Every month")] Monthly = 4
    }

    public static class WorkItemTypes
    {
        // Level in Epic > Feature > Story/Bug > Task. A parent must be a higher level than its children.
        public static int Level(this WorkItemType type) => type switch
        {
            WorkItemType.Epic => 3,
            WorkItemType.Feature => 2,
            WorkItemType.Story or WorkItemType.Bug => 1,
            _ => 0
        };

        // Bootstrap icon and CSS class for the type badge (colours in theme.css).
        public static (string Icon, string Css) Look(this WorkItemType type) => type switch
        {
            WorkItemType.Epic => ("bi-lightning-charge", "wit-epic"),
            WorkItemType.Feature => ("bi-trophy", "wit-feature"),
            WorkItemType.Story => ("bi-book", "wit-story"),
            WorkItemType.Bug => ("bi-bug", "wit-bug"),
            _ => ("bi-check2-square", "wit-task")
        };
    }

    public enum TaskStatus
    {
        Pending = 1,
        InProgress = 2,
        OnHold = 3,
        Completed = 4,
        Cancelled = 5
    }
    public enum TaskPriority
    {
        Low = 1,
        Medium = 2,
        High = 3,
        Critical = 4
    }
    public enum NotificationType
    {
        TaskAssigned = 1,
        TaskUpdated = 2,
        TaskCompleted = 3,

        CommentAdded = 10,

        ProjectAssigned = 20,
        ProjectCompleted = 21,

        EmployeeInvited = 30,

        Mention = 40,

        DeadlineReminder = 50,
        Overdue = 51,

        System = 100
    }
    public enum ReferenceType
    {
        Task = 1,
        Project = 2,
        Comment = 3,
        Employee = 4,
        Department = 5
    }
    public enum NotificationPriority
    {
        Low = 1,
        Normal = 2,
        High = 3,
        Critical = 4
    }

}
