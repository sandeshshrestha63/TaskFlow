using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;
using TaskFlow.Data;
using TaskFlow.Exceptions;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class CompanyService : ICompanyService
    {
        private readonly AppDbContext _context;

        public CompanyService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Company> AddCompanyAsyc(Company company)
        {
            if (string.IsNullOrWhiteSpace(company.Name))
                throw new ValidationException("Company name is required.");

            bool exists = await _context.Companies
                .AnyAsync(x => x.Name == company.Name);

            if (exists)
                throw new ValidationException("A company with this name already exists.");

            await _context.Companies.AddAsync(company);
            await _context.SaveChangesAsync();
            return company;
        }

        public async Task<List<Company>> GetAllCompaniesAsync()
        {
            return await _context.Companies.ToListAsync();
        }

        public async Task<Company?> GetCompanyByIdAsync(int id)
        {
            return await _context.Companies.FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task UpdateCompanyAsync(Company company)
        {
            var existing = await _context.Companies.FirstOrDefaultAsync(x => x.Id == company.Id);

            if (existing != null)
            {
                bool deactivated = existing.IsActive && !company.IsActive;
                existing.Name = company.Name;
                existing.Email = company.Email;
                existing.PhoneNumber = company.PhoneNumber;
                existing.TaxNumber = string.IsNullOrWhiteSpace(company.TaxNumber) ? null : company.TaxNumber.Trim();
                existing.Address = company.Address;
                existing.Subdomain = company.Subdomain;
                existing.PlanId = company.PlanId;
                existing.CustomMaxPeople = company.CustomMaxPeople;
                existing.CustomMaxProjects = company.CustomMaxProjects;
                existing.BillingCycle = company.BillingCycle;
                existing.IsActive = company.IsActive;

                await _context.SaveChangesAsync();
                if (deactivated)
                    await LogOutCompanyUsersAsync(existing.Id);
            }
        }

        // Soft delete: the company and its data stay, its users can no longer log in. Edit can reactivate it.
        public async Task DeactivateCompanyAsync(int id)
        {
            var company = await _context.Companies.FindAsync(id);
            if (company != null && company.IsActive)
            {
                company.IsActive = false;
                await _context.SaveChangesAsync();
                await LogOutCompanyUsersAsync(id);
            }
        }

        // A new security stamp invalidates existing login cookies at the next validation (1 minute).
        private Task LogOutCompanyUsersAsync(int companyId)
        {
            var stamp = Guid.NewGuid().ToString();
            return _context.Users.Where(u => u.CompanyId == companyId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.SecurityStamp, stamp));
        }


        // What every new company starts with (SuperAdmin's Create and self sign-up): task statuses, priorities, and every
        // feature switched on for its admins. The caller saves.
        public static void AddDefaults(AppDbContext db, int companyId)
        {
            var statuses = new List<EmployeeTaskStatus>
            {
                new() { CompanyId = companyId, Name = "Pending", DisplayOrder = 1, IsActive = true, IsSystem = true, IsDefault = true, ColorCode ="#6C757D" },
                new() { CompanyId = companyId, Name = "In Progress", DisplayOrder = 2, IsActive = true, IsSystem = true, ColorCode ="#F59E0B" },
                new() { CompanyId = companyId, Name = "On Hold", DisplayOrder = 3, IsActive = true, IsSystem = true, ColorCode ="#885E3C" },
                new() { CompanyId = companyId, Name = "Completed", DisplayOrder = 4, IsActive = true, IsSystem = true, ColorCode ="#198754" },
                new() { CompanyId = companyId, Name = "Cancelled", DisplayOrder = 5, IsActive = true, IsSystem = true , ColorCode = "#495057"}
            };

            db.EmployeeTaskStatus.AddRange(statuses);

            var priorities = new List<EmployeeTaskPriority>
            {
                new() { CompanyId = companyId, Name = "Low", DisplayOrder = 1, IsDefault = false, IsSystem = true, IsActive = true, ColorCode ="#198754" },
                new() { CompanyId = companyId,Name = "Medium", DisplayOrder = 2, IsDefault = true, IsSystem = true, IsActive = true, ColorCode ="#FFC107" },
                new() { CompanyId = companyId, Name = "High", DisplayOrder = 3, IsDefault = false, IsSystem = true, IsActive = true,ColorCode ="#FD7E14" },
                new() { CompanyId = companyId, Name = "Critical", DisplayOrder = 4, IsDefault = false, IsSystem = true, IsActive = true,ColorCode ="#DC3545" }
            };

            db.TaskPriorities.AddRange(priorities);

            // A new company can use every feature; each employee gets their own defaults when created.
            db.RolePermissions.AddRange(TaskFlow.Constants.Permissions.All.Keys
                .Select(p => new RolePermission { CompanyId = companyId, Role = TaskFlow.Constants.Roles.CompanyAdmin, Permission = p }));
        }
        // A personal data request for someone who has left (deactivated): their name, email, phone, password and sign-in
        // methods are removed, and their notifications and watches deleted. Their work stays (tasks, time, comments) under
        // "Former employee N", so the company's history still adds up. The caller audits and saves. Returns the new name.
        public static async Task<string> RemovePersonalDataAsync(AppDbContext db, ApplicationUser user)
        {
            if (user.IsActive)
                throw new InvalidOperationException("Deactivate the person first.");
            var employee = await db.Employees.FirstOrDefaultAsync(e => e.ApplicationUserId == user.Id);
            var label = $"Former employee {employee?.Id.ToString() ?? user.Id[..8]}";
            var removed = $"removed-{user.Id}@removed.invalid";
            if (employee != null)
            {
                (employee.FirstName, employee.LastName, employee.Email) = ("Former employee", employee.Id.ToString(), removed);
                (employee.EmailNotifications, employee.TimerTaskId, employee.TimerStartedUtc) = (false, null, null);
                db.Notifications.RemoveRange(db.Notifications.Where(n => n.EmployeeId == employee.Id));
                db.TaskWatchers.RemoveRange(db.TaskWatchers.Where(w => w.EmployeeId == employee.Id));
                db.Leaves.RemoveRange(db.Leaves.Where(l => l.EmployeeId == employee.Id));
                employee.SavedFilters = null;
            }
            user.FullName = label;
            (user.Email, user.NormalizedEmail, user.UserName, user.NormalizedUserName) = (removed, removed.ToUpperInvariant(), removed, removed.ToUpperInvariant());
            (user.PhoneNumber, user.PasswordHash, user.TwoFactorEnabled, user.EmailConfirmed) = (null, null, false, false);
            (user.LockoutEnabled, user.LockoutEnd, user.SecurityStamp) = (true, DateTimeOffset.MaxValue, Guid.NewGuid().ToString());
            db.UserLogins.RemoveRange(db.UserLogins.Where(l => l.UserId == user.Id));
            db.UserTokens.RemoveRange(db.UserTokens.Where(t => t.UserId == user.Id));
            return label;
        }

        // Everything a company has, as a ZIP of CSV files (open in Excel) plus its attachments, for keeping or for moving to
        // another tool; with employeeId, only that person's own data (a personal data request), without projects and sprints. Deleted items are left out. Times ending in "(UTC)" are UTC; other dates are calendar dates.
        public static async Task WriteExportAsync(AppDbContext db, int companyId, string storageRoot, Stream output, int? employeeId = null)
        {
            var people = await db.Employees.Where(e => e.CompanyId == companyId && (employeeId == null || e.Id == employeeId))
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName, e.Email, e.CreatedAt, Active = e.ApplicationUser == null || e.ApplicationUser.IsActive })
                .ToListAsync();
            var name = people.ToDictionary(p => p.Id, p => p.Name);
            string? Person(int? id) => id is int i && name.TryGetValue(i, out var n) ? n : null;

            using var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true);
            void Csv(string file, string[] header, IEnumerable<object?[]> rows)
            {
                using var writer = new StreamWriter(zip.CreateEntry(file).Open(), new System.Text.UTF8Encoding(true));   // BOM: Excel reads Nepali text right
                writer.WriteLine(TaskFlow.Helpers.CsvHelper.Row(header));
                foreach (var row in rows)
                    writer.WriteLine(TaskFlow.Helpers.CsvHelper.Row(row));
            }

            Csv("people.csv", new[] { "Id", "Name", "Email", "Active", "Added (UTC)" },
                people.Select(p => new object?[] { p.Id, p.Name, p.Email, p.Active ? "Yes" : "No", p.CreatedAt.ToString("yyyy-MM-dd HH:mm") }));

            var projects = employeeId != null ? new() : await db.Projects.Where(p => p.CompanyId == companyId && !p.IsDeleted)
                .Select(p => new { p.Id, p.Name, p.Description, Status = p.ProjectStatus.Name, Priority = p.ProjectPriority.Name, p.StartDate, p.TargetEndDate, p.CreatedByEmployeeId, p.CreatedDate })
                .OrderBy(p => p.Id).ToListAsync();
            Csv("projects.csv", new[] { "Id", "Name", "Description", "Status", "Priority", "Start", "Target end", "Created by", "Created (UTC)" },
                projects.Select(p => new object?[] { p.Id, p.Name, p.Description, p.Status, p.Priority, p.StartDate, p.TargetEndDate, Person(p.CreatedByEmployeeId), p.CreatedDate.ToString("yyyy-MM-dd HH:mm") }));

            var sprints = employeeId != null ? new() : await db.Sprints.Where(s => s.CompanyId == companyId && !s.IsDeleted)
                .Select(s => new { s.Id, Project = s.Project.Name, s.Name, s.Goal, Status = s.SprintStatus.Name, s.StartDate, s.EndDate, s.CompletedDate, s.RetroWentWell, s.RetroToImprove, s.RetroActions })
                .OrderBy(s => s.Id).ToListAsync();
            Csv("sprints.csv", new[] { "Id", "Project", "Name", "Goal", "Status", "Start", "End", "Completed", "Went well", "To improve", "Actions" },
                sprints.Select(s => new object?[] { s.Id, s.Project, s.Name, s.Goal, s.Status, s.StartDate, s.EndDate, s.CompletedDate, s.RetroWentWell, s.RetroToImprove, s.RetroActions }));

            var taskFields = TaskField.Parse(await db.Companies.Where(c => c.Id == companyId).Select(c => c.TaskFields).FirstOrDefaultAsync());
            var tasks = await db.EmployeeTasks.Where(t => t.CompanyId == companyId && !t.IsDeleted && (employeeId == null || t.AssignedToEmployeeId == employeeId || t.CreatedByEmployeeId == employeeId))
                .Select(t => new
                {
                    t.Id, t.WorkItemType, t.Title, t.Description, Project = db.Projects.Where(p => p.Id == t.ProjectId).Select(p => p.Name).FirstOrDefault(), Sprint = t.Sprint == null ? null : t.Sprint.Name,
                    t.ParentTaskId, Status = t.EmployeeTaskStatus.Name, Priority = t.EmployeeTaskPriority.Name, t.AssignedToEmployeeId, t.CreatedByEmployeeId,
                    t.StartDate, t.DueDate, t.CompletedDate, t.EstimatedHours, t.ActualHours, t.RemainingHours, t.StoryPoints, t.Labels, t.Checklist, t.CreatedDate, t.FieldValues
                })
                .OrderBy(t => t.Id).ToListAsync();
            Csv("tasks.csv", new[] { "Id", "Type", "Title", "Description", "Project", "Sprint", "Parent Id", "Status", "Priority", "Assigned to", "Created by",
                    "Start", "Due", "Completed", "Estimated hours", "Logged hours", "Remaining hours", "Story points", "Labels", "Checklist", "Created (UTC)", "Custom fields" },
                tasks.Select(t => new object?[] { t.Id, t.WorkItemType, t.Title, t.Description, t.Project, t.Sprint, t.ParentTaskId, t.Status, t.Priority,
                    Person(t.AssignedToEmployeeId), Person(t.CreatedByEmployeeId), t.StartDate, t.DueDate, t.CompletedDate, t.EstimatedHours, t.ActualHours,
                    t.RemainingHours, t.StoryPoints, t.Labels, t.Checklist, t.CreatedDate.ToString("yyyy-MM-dd HH:mm"), TaskField.Describe(taskFields, t.FieldValues) }));

            var time = await db.TimeEntries.Where(e => e.CompanyId == companyId && (employeeId == null || e.EmployeeId == employeeId))
                .Select(e => new { e.EmployeeTaskId, Task = db.EmployeeTasks.Where(t => t.Id == e.EmployeeTaskId).Select(t => t.Title).FirstOrDefault(), e.EmployeeId, e.WorkDate, e.Hours })
                .OrderBy(e => e.WorkDate).ToListAsync();
            Csv("time.csv", new[] { "Task Id", "Task", "Person", "Date", "Hours" },
                time.Select(e => new object?[] { e.EmployeeTaskId, e.Task, Person(e.EmployeeId), e.WorkDate, e.Hours }));

            var comments = await db.TaskComments.Where(c => c.CompanyId == companyId && (employeeId == null || c.CreatedByEmployeeId == employeeId))
                .Select(c => new { c.EmployeeTaskId, c.CreatedByEmployeeId, c.Comment, c.CreatedDate })
                .OrderBy(c => c.CreatedDate).ToListAsync();
            Csv("comments.csv", new[] { "Task Id", "Person", "Comment", "Written (UTC)" },
                comments.Select(c => new object?[] { c.EmployeeTaskId, Person(c.CreatedByEmployeeId), c.Comment, c.CreatedDate.ToString("yyyy-MM-dd HH:mm") }));

            var leave = await db.Leaves.Where(l => l.CompanyId == companyId && (employeeId == null || l.EmployeeId == employeeId))
                .Select(l => new { l.EmployeeId, l.FromDate, l.ToDate, l.Note }).OrderBy(l => l.FromDate).ToListAsync();
            Csv("leave.csv", new[] { "Person", "From", "To", "Note" },
                leave.Select(l => new object?[] { Person(l.EmployeeId), l.FromDate, l.ToDate, l.Note }));

            // Attachment files go in attachments/<task id>/<attachment id>-<name>; a file missing on disk is listed but not copied.
            var attachments = await db.EmployeeTaskAttachments.Where(a => a.CompanyId == companyId && (employeeId == null || a.EmployeeId == employeeId))
                .Select(a => new { a.Id, a.EmployeeTaskId, a.OriginalFileName, a.FilePath, a.FileSize, a.EmployeeId, a.UploadedDate })
                .OrderBy(a => a.Id).ToListAsync();
            var listed = new List<object?[]>();
            foreach (var a in attachments)
            {
                var entry = $"attachments/{a.EmployeeTaskId}/{a.Id}-{Path.GetFileName(a.OriginalFileName)}";
                var path = Path.Combine(storageRoot, a.FilePath.Replace('/', Path.DirectorySeparatorChar));
                bool found = File.Exists(path);
                if (found)
                    System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, path, entry);
                listed.Add(new object?[] { a.EmployeeTaskId, a.OriginalFileName, found ? entry : "(file missing)", a.FileSize, Person(a.EmployeeId), a.UploadedDate.ToString("yyyy-MM-dd HH:mm") });
            }
            Csv("attachments.csv", new[] { "Task Id", "File", "In this ZIP", "Bytes", "Uploaded by", "Uploaded (UTC)" }, listed);
        }
    }
}
