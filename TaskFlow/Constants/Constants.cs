namespace TaskFlow.Constants
{
    public class Constants
    {
    }
    public static class Roles
    {
        public const string SuperAdmin = "SuperAdmin";
        public const string CompanyAdmin = "CompanyAdmin";
        public const string Employee = "Employee";
        // Roles that must use two-factor sign-in.
        public static bool IsAdmin(IEnumerable<string> roles) => roles.Contains(SuperAdmin) || roles.Contains(CompanyAdmin);
    }
    public static class Policies
    {
        public const string SuperAdminOnly = "SuperAdminOnly";
        public const string CompanyAccess = "CompanyAccess";
    }
    // Each code is also a policy name: [Authorize(Policy = Permissions.ProjectsView)].
    // Two levels: the SuperAdmin picks what each company can use; the company Admin picks what its Employees
    // can use, within that. A user passes when their login carries the permission claim (see the claims factory).
    // SuperAdmin has no company, so company work pages are not for them (they manage companies and users).
    public static class Permissions
    {
        public const string ClaimType = "permission";

        public const string ProjectsView = "Projects.View";
        public const string ProjectsManage = "Projects.Manage";
        public const string MembersManage = "Members.Manage";
        public const string SprintsView = "Sprints.View";
        public const string SprintsManage = "Sprints.Manage";
        public const string TasksView = "Tasks.View";
        public const string TasksManage = "Tasks.Manage";
        public const string SettingsManage = "Settings.Manage";

        public static readonly Dictionary<string, string> All = new()
        {
            [ProjectsView] = "View projects and backlog",
            [ProjectsManage] = "Create, edit and archive projects",
            [MembersManage] = "Add, edit and remove project members",
            [SprintsView] = "View sprints",
            [SprintsManage] = "Create, edit, delete and plan sprints; assign backlog tasks",
            [TasksView] = "View tasks and download attachments",
            [TasksManage] = "Create and edit tasks, change status, comment, upload attachments",
            [SettingsManage] = "Manage task statuses and priorities",
        };

        // A new company can use everything; its Employees start with these.
        public static readonly string[] EmployeeDefaults = { ProjectsView, SprintsView, TasksView, TasksManage };

        public static bool Has(System.Security.Claims.ClaimsPrincipal user, string permission) =>
            user.HasClaim(ClaimType, permission);
    }
    public static class CustomClaims
    {
        public const string CompanyId = "CompanyId";
        public const string EmployeeId = "EmployeeId";
        public const string FullName = "FullName";
        // Present while a SuperAdmin views a company read-only; value = company name.
        public const string ViewAsCompany = "ViewAsCompany";
        // The company's IANA time zone id (see Company.TimeZoneId).
        public const string TimeZone = "TimeZone";
        // Present while an admin (CompanyAdmin or SuperAdmin) hasn't set up two-factor sign-in; they are sent to set it up.
        public const string TwoFactorRequired = "TwoFactorRequired";
        // The user's saved theme ("light", "dark", "system"); applied by _ThemeScript on every device.
        public const string Theme = "Theme";
        // The company's logo file name (Company.LogoFile), shown in the sidebar.
        public const string CompanyLogo = "CompanyLogo";
        public const string CompanyName = "CompanyName";
        // The company's subscription: "Trial|2026-12-21" (state and its date, Company.Billing). Absent when not billed.
        public const string Billing = "Billing";
    }
    public static class TempDataKeys
    {
        public const string Success = "success";
        public const string Error = "error";
    }

    public static class TaskActivityTypes
    {
        public const string Created = "Created";
        public const string Updated = "Updated";
        public const string Assigned = "Assigned";
        public const string PriorityChanged = "Priority Changed";
        public const string StatusChanged = "Status Changed";
        public const string CommentAdded = "Comment Added";
        public const string Completed = "Completed";
        public const string AttachmentUploaded = "Attachment Uploaded";
        public const string AttachmentDeleted = "Attachment Deleted";
        public const string TimeLogged = "Time Logged";
    }
    public static class CustomSettings
    {
        public const string AttachmentSettings = "AttachmentSettings";
    }
    public static class ErrorMessages
    {
        public const string TaskNotFound = "Task not found.";

        public const string NoFilesSelected = "Please select at least one file.";

        public const string FileTypeNotAllowed = "The selected file type is not allowed.";

        public const string FileIsEmpty = "The selected file is empty.";
    }
    public static class DashboardFilters
    {
        public const string Active = "active";

        public const string CompletedToday = "completedtoday";

        public const string Overdue = "overdue";

        public const string DueToday = "duetoday";

        public const string Critical = "critical";
    }

    public static class SprintStatusConstants
    {
        public const int Planning = 1;
        public const int Active = 2;
        public const int Completed = 3;
        public const int Cancelled = 4;
        public const int Archived = 5;
    }

    public static class TaskStatusConstants
    {
        public const int Todo = 1;
        public const int InProgress = 2;
        public const int Review = 3;
        public const int Blocked = 4;
        public const int Completed = 5;
    }

    public static class TaskStatusNames
    {
        public const string Todo = "To Do";
        public const string InProgress = "In Progress";
        public const string Review = "Review";
        public const string Blocked = "Blocked";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";
    }
}

