using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Data
{
    public class AppDbContext : IdentityDbContext<ApplicationUser>
    {
        private readonly ICurrentUserServices? _currentUser;

        // Set for the one write a read-only (expired) company must still make: paying (KhaltiClient.ConfirmAsync and starting a payment).
        public bool AllowWhileReadOnly { get; set; }

        // Company filter is off for the SuperAdmin and when nobody is logged in yet (startup seeding, the login itself).
        // A SuperAdmin viewing a company ("View as") is filtered to that company like a normal user.
        private bool CompanyFilterOff => _currentUser == null || !_currentUser.IsAuthenticated
            || (_currentUser.IsSuperAdmin && !_currentUser.IsViewingAsCompany);
        private int CurrentCompanyId => _currentUser?.CompanyId ?? 0;

        public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUserServices? currentUser = null) : base(options)
        {
            _currentUser = currentUser;
            // This constructor receives database configuration from ASP.NET Core's Dependency Injection system.

            // DbContextOptions<AppDbContext> contains all database-related settings such as:
            // - Connection string (SQL Server, etc.)
            // - Database provider (UseSqlServer, SQLite, etc.)
            // - Lazy loading / tracking behavior
            // - Other EF Core configuration options

            // : base(options)
            // This passes the configuration to the base DbContext class (EF Core engine),
            // so it knows HOW and WHERE to connect to the database.

            // Without this, EF Core would not know:
            // - Which database to connect to
            // - How to build the database model
            // - How to execute queries
        }
        public DbSet<Company> Companies { get; set; }

        public DbSet<Employee> Employees { get; set; }
        public DbSet<EmployeeTask> EmployeeTasks { get; set; }

        public DbSet<EmployeeTaskStatus> EmployeeTaskStatus { get; set; }

        public DbSet<EmployeeTaskPriority> TaskPriorities { get; set; }

        public DbSet<TaskComment> TaskComments { get; set; }
        public DbSet<TaskActivity> TaskActivities { get; set; }
        public DbSet<EmployeeTaskAttachment> EmployeeTaskAttachments { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Project> Projects { get; set; }
        public DbSet<ProjectStatus> ProjectStatus { get; set; }
        public DbSet<ProjectPriority> ProjectPriorities { get; set; }
        public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
        public DbSet<ProjectRole> ProjectRoles => Set<ProjectRole>();
        public DbSet<Sprint> Sprints { get; set; }
        public DbSet<SprintStatus> SprintStatuses { get; set; }
        public DbSet<RolePermission> RolePermissions { get; set; }
        public DbSet<PermissionChangeLog> PermissionChangeLogs { get; set; }
        public DbSet<TimeEntry> TimeEntries { get; set; }
        public DbSet<TaskDependency> TaskDependencies { get; set; }
        public DbSet<TaskWatcher> TaskWatchers { get; set; }
        public DbSet<TaskTemplate> TaskTemplates { get; set; }
        public DbSet<SubscriptionPlan> SubscriptionPlans { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<Invoice> Invoices { get; set; }
        public DbSet<Announcement> Announcements { get; set; }
        public DbSet<Leave> Leaves { get; set; }

        // Every query on these tables sees only the logged-in user's company.
        private void FilterByCompany<T>(ModelBuilder modelBuilder) where T : class =>
            modelBuilder.Entity<T>().HasQueryFilter(e => CompanyFilterOff || EF.Property<int>(e, "CompanyId") == CurrentCompanyId);

        // Blocks writes to another company's rows, e.g. an entity built from a tampered form.
        private void EnsureOwnCompany()
        {
            // "View as" is read-only: refuse every write except the SuperAdmin's own login row (needed to exit).
            if (_currentUser?.IsViewingAsCompany == true && ChangeTracker.Entries().Any(e =>
                    (e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) && e.Entity is not ApplicationUser))
                throw new UnauthorizedAccessException("Viewing a company is read-only. Exit the view to make changes.");
            // Subscription ran out: read-only the same way (your own login row still saves, e.g. theme or signing in).
            if (_currentUser?.IsCompanyReadOnly == true && !_currentUser.IsSuperAdmin && !AllowWhileReadOnly && ChangeTracker.Entries().Any(e =>
                    (e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) && e.Entity is not ApplicationUser))
                throw new UnauthorizedAccessException("Your company's TaskFlow subscription has run out, so everything is read-only until it's renewed. Nothing has been deleted. Your company admin can see the details under Company Settings → Billing.");

            if (CompanyFilterOff) return;
            var foreign = ChangeTracker.Entries()
                .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                .Where(e => e.Metadata.FindProperty("CompanyId") != null && e.Metadata.ClrType != typeof(ApplicationUser))
                .Any(e => (int?)e.Property("CompanyId").CurrentValue != CurrentCompanyId
                       || (e.State != EntityState.Added && (int?)e.Property("CompanyId").OriginalValue != CurrentCompanyId));
            if (foreign)
                throw new UnauthorizedAccessException("Attempt to save data belonging to another company.");

            // Ids from forms (project, sprint, assignee, status, priority...) must point to rows this company can see.
            // shortcut: one sync Find per changed reference, fine at this size; batch the lookups if saves get slow.
            foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList())
            {
                foreach (var fk in entry.Metadata.GetForeignKeys())
                {
                    var principal = fk.PrincipalEntityType;
                    if (principal.FindProperty("CompanyId") == null || principal.ClrType == typeof(ApplicationUser) || fk.Properties.Count != 1)
                        continue;

                    var prop = entry.Property(fk.Properties[0].Name);
                    if (prop.CurrentValue == null || (entry.State == EntityState.Modified && !prop.IsModified))
                        continue;

                    if (Find(principal.ClrType, prop.CurrentValue) == null) // Find applies the company filter
                        throw new UnauthorizedAccessException($"{principal.ClrType.Name} {prop.CurrentValue} does not belong to your company.");
                }
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            EnsureOwnCompany();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            EnsureOwnCompany();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            FilterByCompany<Employee>(modelBuilder);
            FilterByCompany<EmployeeTask>(modelBuilder);
            FilterByCompany<EmployeeTaskStatus>(modelBuilder);
            FilterByCompany<EmployeeTaskPriority>(modelBuilder);
            FilterByCompany<Notification>(modelBuilder);
            FilterByCompany<Project>(modelBuilder);
            FilterByCompany<Sprint>(modelBuilder);
            FilterByCompany<ProjectMember>(modelBuilder);
            FilterByCompany<TaskComment>(modelBuilder);
            FilterByCompany<TaskActivity>(modelBuilder);
            FilterByCompany<EmployeeTaskAttachment>(modelBuilder);
            FilterByCompany<RolePermission>(modelBuilder);
            FilterByCompany<PermissionChangeLog>(modelBuilder);
            FilterByCompany<TimeEntry>(modelBuilder);
            FilterByCompany<TaskDependency>(modelBuilder);
            FilterByCompany<TaskWatcher>(modelBuilder);
            FilterByCompany<TaskTemplate>(modelBuilder);
            FilterByCompany<Payment>(modelBuilder);
            FilterByCompany<Invoice>(modelBuilder);
            FilterByCompany<Leave>(modelBuilder);
            modelBuilder.Entity<Leave>().HasIndex(l => new { l.CompanyId, l.ToDate });
            modelBuilder.Entity<Leave>().HasOne(l => l.Employee).WithMany().HasForeignKey(l => l.EmployeeId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<Employee>().Property(e => e.SavedFilters).HasMaxLength(4000);
            modelBuilder.Entity<Project>().Property(p => p.Milestones).HasMaxLength(4000);
            modelBuilder.Entity<TimeEntry>().Property(x => x.Hours).HasPrecision(6, 2);
            modelBuilder.Entity<TimeEntry>().HasIndex(x => new { x.CompanyId, x.WorkDate });
            // A company address (subdomain) belongs to one company only.
            modelBuilder.Entity<Company>().HasIndex(x => x.Subdomain).IsUnique().HasFilter("[Subdomain] IS NOT NULL");
            modelBuilder.Entity<Company>().Property(x => x.Subdomain).HasMaxLength(30);
            modelBuilder.Entity<Company>().Property(x => x.LogoFile).HasMaxLength(60);
            modelBuilder.Entity<Company>().HasOne(c => c.Plan).WithMany().HasForeignKey(c => c.PlanId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<SubscriptionPlan>().Property(p => p.PriceMonthly).HasPrecision(18, 2);
            modelBuilder.Entity<SubscriptionPlan>().Property(p => p.PriceYearly).HasPrecision(18, 2);
            modelBuilder.Entity<Payment>().Property(p => p.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<Invoice>().Property(i => i.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<Invoice>().HasOne(i => i.Payment).WithMany().HasForeignKey(i => i.PaymentId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<Invoice>().HasOne(i => i.Company).WithMany().HasForeignKey(i => i.CompanyId).OnDelete(DeleteBehavior.NoAction);
            // One record per online payment, even when the return page and the hourly check confirm it at the same moment.
            modelBuilder.Entity<Payment>().HasIndex(p => new { p.CompanyId, p.Method, p.Reference }).IsUnique().HasFilter("[Method] IN ('Khalti', 'eSewa')");

            // Both links point at tasks; tasks are soft-deleted, so nothing cascades (SQL Server also refuses two cascade paths).
            modelBuilder.Entity<TaskDependency>().HasOne(d => d.Task).WithMany(t => t.BlockedBy).HasForeignKey(d => d.TaskId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TaskDependency>().HasOne(d => d.BlockedByTask).WithMany().HasForeignKey(d => d.BlockedByTaskId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TaskDependency>().HasIndex(d => new { d.TaskId, d.BlockedByTaskId }).IsUnique();
            modelBuilder.Entity<TaskWatcher>().HasOne(w => w.Task).WithMany().HasForeignKey(w => w.TaskId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TaskWatcher>().HasOne(w => w.Employee).WithMany().HasForeignKey(w => w.EmployeeId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TaskWatcher>().HasIndex(w => new { w.TaskId, w.EmployeeId }).IsUnique();
            modelBuilder.Entity<TimeEntry>().HasOne<EmployeeTask>().WithMany().HasForeignKey(x => x.EmployeeTaskId).OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TimeEntry>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<RolePermission>(entity =>
            {
                entity.Property(x => x.Role).HasMaxLength(50);
                entity.Property(x => x.Permission).HasMaxLength(100);
                // No filter: the company-level rows (UserId = null) must be unique too.
                entity.HasIndex(x => new { x.CompanyId, x.Role, x.UserId, x.Permission }).IsUnique().HasFilter(null);
                entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.CreatedByEmployee)
                .WithMany(x => x.CreatedTasks)
                .HasForeignKey(x => x.CreatedByEmployeeId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.AssignedToEmployee)
                .WithMany(x => x.AssignedTasks)
                .HasForeignKey(x => x.AssignedToEmployeeId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.EmployeeTaskStatus)
                .WithMany(x => x.Tasks)
                .HasForeignKey(x => x.EmployeeTaskStatusId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.EmployeeTaskPriority)
                .WithMany(x => x.Tasks)
                .HasForeignKey(x => x.EmployeeTaskPriorityId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<TaskComment>()
                .HasOne(x => x.EmployeeTask)
                .WithMany(x => x.Comments)
                .HasForeignKey(x => x.EmployeeTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TaskComment>()
                .HasOne(x => x.CreatedByEmployee)
                .WithMany()
                .HasForeignKey(x => x.CreatedByEmployeeId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<EmployeeTask>()
                .Property(x => x.EstimatedHours)
                .HasPrecision(18, 2);

            modelBuilder.Entity<EmployeeTask>()
                .Property(x => x.ActualHours)
                .HasPrecision(18, 2);

            modelBuilder.Entity<EmployeeTask>()
                .Property(x => x.RemainingHours)
                .HasPrecision(18, 2);

            modelBuilder.Entity<EmployeeTask>()
                .HasOne(x => x.ParentTask)
                .WithMany(x => x.SubTasks)
                .HasForeignKey(x => x.ParentTaskId)
                .OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<Employee>()
                .HasOne(x => x.ApplicationUser)
                .WithOne()
                .HasForeignKey<Employee>(x => x.ApplicationUserId)
                .OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<TaskActivity>()
                .HasOne(x => x.EmployeeTask)
                .WithMany(x => x.Activities)
                .HasForeignKey(x => x.EmployeeTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TaskActivity>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<EmployeeTaskAttachment>()
                .HasOne(x => x.EmployeeTask)
                .WithMany(x => x.Attachments)
                .HasForeignKey(x => x.EmployeeTaskId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<EmployeeTaskAttachment>()
                .HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.NoAction);
            modelBuilder.Entity<Notification>()
                .HasOne(n => n.Company)
                .WithMany()
                .HasForeignKey(n => n.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Notification>()
                .HasOne(n => n.Employee)
                .WithMany()
                .HasForeignKey(n => n.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Notification>()
                .HasOne(n => n.CreatedByEmployee)
                .WithMany()
                .HasForeignKey(n => n.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Notification>()
                .HasOne(n => n.UpdatedByEmployee)
                .WithMany()
                .HasForeignKey(n => n.UpdatedBy)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Project>()
                .HasOne(x => x.Company)
                .WithMany()
                .HasForeignKey(x => x.CompanyId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Project>()
                .HasOne(x => x.CreatedByEmployee)
                .WithMany()
                .HasForeignKey(x => x.CreatedByEmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Project>()
                .HasOne(x => x.ProjectStatus)
                .WithMany(x => x.Projects)
                .HasForeignKey(x => x.ProjectStatusId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Project>()
                .HasOne(x => x.ProjectPriority)
                .WithMany(x => x.Projects)
                .HasForeignKey(x => x.ProjectPriorityId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Project>()
    .HasMany(x => x.ProjectMembers)
    .WithOne(x => x.Project)
    .HasForeignKey(x => x.ProjectId)
    .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Employee>()
    .HasMany(x => x.ProjectMembers)
    .WithOne(x => x.Employee)
    .HasForeignKey(x => x.EmployeeId)
    .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<ProjectRole>()
    .HasMany(x => x.ProjectMembers)
    .WithOne(x => x.ProjectRole)
    .HasForeignKey(x => x.ProjectRoleId)
    .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ProjectMember>(entity =>
            {
                entity.Property(x => x.DailyCapacityHours)
                      .HasPrecision(5, 2);

                entity.Property(x => x.AllocationPercent)
                      .HasDefaultValue(100);

                entity.Property(x => x.IsBillable)
                      .HasDefaultValue(true);

                entity.Property(x => x.IsActive)
                      .HasDefaultValue(true);

                entity.HasIndex(x => x.ProjectId);

                entity.HasIndex(x => x.EmployeeId);

                entity.HasIndex(x => x.ProjectRoleId);

                entity.HasIndex(x => new
                {
                    x.ProjectId,
                    x.EmployeeId
                });
            });

            modelBuilder.Entity<ProjectRole>(entity =>
            {
                entity.Property(x => x.Name)
                      .HasMaxLength(100);

                entity.Property(x => x.Description)
                      .HasMaxLength(500);

                entity.Property(x => x.IsSystem)
                      .HasDefaultValue(true);

                entity.Property(x => x.IsActive)
                      .HasDefaultValue(true);

                // Unique per company; built-in roles (CompanyId null) are unique among themselves.
                entity.HasIndex(x => new { x.CompanyId, x.Name })
                      .IsUnique()
                      .HasFilter(null);

                // Each company sees the built-in roles plus its own.
                entity.HasQueryFilter(r => CompanyFilterOff || r.CompanyId == null || r.CompanyId == CurrentCompanyId);

                entity.HasOne<Company>().WithMany().HasForeignKey(r => r.CompanyId).OnDelete(DeleteBehavior.NoAction);
            });
            modelBuilder.Entity<SprintStatus>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Name)
                    .IsRequired()
                    .HasMaxLength(100);

                entity.Property(e => e.Description)
                    .HasMaxLength(500);

                entity.Property(e => e.BadgeColor)
                    .HasMaxLength(30);

                entity.HasMany(e => e.Sprints)
                    .WithOne(e => e.SprintStatus)
                    .HasForeignKey(e => e.SprintStatusId)
                    .OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Sprint>(entity =>
            {
                entity.HasKey(e => e.Id);

                entity.Property(e => e.Name)
                    .IsRequired()
                    .HasMaxLength(200);

                entity.Property(e => e.Goal)
                    .HasMaxLength(500);

                entity.Property(e => e.CreatedAt)
                    .HasDefaultValueSql("GETUTCDATE()");


                entity.HasOne(e => e.Project)
                    .WithMany(p => p.Sprints)
                    .HasForeignKey(e => e.ProjectId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.SprintStatus)
                    .WithMany(s => s.Sprints)
                    .HasForeignKey(e => e.SprintStatusId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.CreatedByEmployee)
                    .WithMany()
                    .HasForeignKey(e => e.CreatedByEmployeeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.UpdatedByEmployee)
                    .WithMany()
                    .HasForeignKey(e => e.UpdatedByEmployeeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasOne(e => e.DeletedByEmployee)
                    .WithMany()
                    .HasForeignKey(e => e.DeletedByEmployeeId)
                    .OnDelete(DeleteBehavior.Restrict);

                entity.HasMany(e => e.Tasks)
                    .WithOne(t => t.Sprint)
                    .HasForeignKey(t => t.SprintId)
                    .OnDelete(DeleteBehavior.SetNull);



                entity.HasIndex(e => new
                {
                    e.ProjectId,
                    e.Name
                }).IsUnique();

                entity.HasIndex(e => e.ProjectId);

                entity.HasIndex(e => e.SprintStatusId);

                entity.HasIndex(e => new
                {
                    e.StartDate,
                    e.EndDate
                });

            });

            modelBuilder.Entity<Notification>()
                .HasIndex(x => new
                {
                    x.EmployeeId,
                    x.IsDeleted,
                    x.CreatedDate
                });

            modelBuilder.Entity<Notification>()
                .HasIndex(x => new
                {
                    x.EmployeeId,
                    x.IsRead,
                    x.IsDeleted
                });

            // Child tables carry CompanyId too, so company filtering needs no joins. FK also creates the index.
            foreach (var type in new[] { typeof(Sprint), typeof(ProjectMember), typeof(TaskComment), typeof(TaskActivity), typeof(EmployeeTaskAttachment), typeof(RolePermission), typeof(PermissionChangeLog), typeof(TimeEntry) })
            {
                modelBuilder.Entity(type)
                    .HasOne(typeof(Company))
                    .WithMany()
                    .HasForeignKey(nameof(Sprint.CompanyId))
                    .OnDelete(DeleteBehavior.NoAction);
            }

        }
    }
}
