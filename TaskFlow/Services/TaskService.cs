using Microsoft.EntityFrameworkCore;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.DTOs.Notification;
using TaskFlow.Extensions;
using TaskFlow.Helpers;
using TaskFlow.Interfaces;
using TaskFlow.Models;
using TaskFlow.ViewModels;
using TaskFlow.ViewModels.EmployeeTask;

namespace TaskFlow.Services
{
    // Every change to a task, with its history entry and notifications, in one place:
    // the task pages and the sprint board both go through here, so the rules can't drift apart.
    // Methods return an error message for the user, or null when the change was saved.
    public class TaskService
    {
        private readonly AppDbContext _db;
        private readonly ICurrentUserServices _currentUser;
        private readonly ITaskActivityService _activity;
        private readonly INotificationService _notifications;

        public TaskService(AppDbContext db, ICurrentUserServices currentUser, ITaskActivityService activity, INotificationService notifications)
        {
            _db = db;
            _currentUser = currentUser;
            _activity = activity;
            _notifications = notifications;
        }

        private int CompanyId => _currentUser.CompanyId;
        private int Me => _currentUser.EmployeeId;

        public async Task<string?> CreateAsync(EmployeeTaskDataVM vm)
        {
            if (await CheckReferencesAsync(vm, existing: null) is string error)
                return error;

            var defaultStatus = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(x => x.IsDefault && x.IsActive);
            if (defaultStatus == null)
                return "No default task status has been set up. Mark one as default under Task Status.";

            var task = new EmployeeTask
            {
                Title = vm.Title,
                Description = vm.Description,
                ProjectId = NullIfZero(vm.ProjectId),
                SprintId = NullIfZero(vm.SprintId),
                CompanyId = CompanyId,
                CreatedByEmployeeId = Me,
                AssignedToEmployeeId = vm.AssignedToEmployeeId,
                EmployeeTaskPriorityId = vm.EmployeeTaskPriorityId,
                EmployeeTaskStatusId = defaultStatus.Id,
                DueDate = vm.DueDate,
                EstimatedHours = vm.EstimatedHours,
                StoryPoints = vm.StoryPoints,
                RemainingHours = vm.RemainingHours,
                ParentTaskId = vm.ParentTaskId,
                WorkItemType = vm.WorkItemType,
                CreatedDate = DateTime.UtcNow
            };
            _db.EmployeeTasks.Add(task);
            await _db.SaveChangesAsync();

            await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.Created, $"Task '{task.Title}' was created.");
            if (task.AssignedToEmployeeId != Me)
                await NotifyAsync(task, "New Task Assigned", $"You have been assigned the task '{task.Title}'.",
                    NotificationType.TaskAssigned, NotificationPriority.Normal, vm.AssignedToEmployeeId);
            return null;
        }

        public async Task<string?> UpdateAsync(EmployeeTaskDataVM vm)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == vm.Id && !x.IsDeleted);
            if (task == null)
                return "Task not found.";
            if (await CheckReferencesAsync(vm, task) is string error)
                return error;

            var oldAssignee = task.AssignedToEmployeeId;
            var oldPriorityId = task.EmployeeTaskPriorityId;
            var oldDueDate = task.DueDate;

            task.Title = vm.Title;
            task.Description = vm.Description;
            task.AssignedToEmployeeId = vm.AssignedToEmployeeId;
            task.EmployeeTaskPriorityId = vm.EmployeeTaskPriorityId;
            task.DueDate = vm.DueDate;
            task.EstimatedHours = vm.EstimatedHours;
            task.StoryPoints = vm.StoryPoints;
            task.RemainingHours = vm.RemainingHours;
            task.ParentTaskId = vm.ParentTaskId;
            task.WorkItemType = vm.WorkItemType;
            task.SprintId = NullIfZero(vm.SprintId);
            task.ProjectId = NullIfZero(vm.ProjectId);
            task.UpdatedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.Updated, "Task details updated.");
            if (oldAssignee != vm.AssignedToEmployeeId)
            {
                await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.Assigned, "Task assignment was changed.");
                await NotifyAsync(task, "Task Reassigned", $"You have been assigned the task '{task.Title}'.",
                    NotificationType.TaskAssigned, NotificationPriority.High, vm.AssignedToEmployeeId);
            }
            if (oldDueDate != vm.DueDate)
                await NotifyAsync(task, "Task Due Date Updated", $"The due date for '{task.Title}' has been updated.",
                    NotificationType.TaskUpdated, NotificationPriority.Normal, vm.AssignedToEmployeeId);
            if (oldPriorityId != vm.EmployeeTaskPriorityId)
            {
                var oldName = await PriorityNameAsync(oldPriorityId);
                var newName = await PriorityNameAsync(vm.EmployeeTaskPriorityId);
                await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.PriorityChanged, $"Priority changed from '{oldName}' to '{newName}'.");
                await NotifyAsync(task, "Task Priority Updated", $"The priority for '{task.Title}' has been changed from '{oldName}' to '{newName}'.",
                    NotificationType.TaskUpdated, NotificationPriority.Normal, vm.AssignedToEmployeeId);
            }
            return null;
        }

        // Used by the task page and the sprint board. CompletedDate is set when a task becomes Completed and
        // cleared if it is reopened (dashboards and burndown rely on it). Changed is false when nothing changed.
        public async Task<(string? Error, bool Changed)> ChangeStatusAsync(int taskId, int statusId)
        {
            var task = await _db.EmployeeTasks.Include(x => x.EmployeeTaskStatus).FirstOrDefaultAsync(x => x.Id == taskId && !x.IsDeleted);
            // The company filter limits this to the user's own statuses.
            var newStatus = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(s => s.Id == statusId && s.IsActive);
            if (task == null)
                return ("Task not found.", false);
            if (newStatus == null)
                return ("Status not found.", false);
            if (task.EmployeeTaskStatusId == newStatus.Id)
                return (null, false);

            var oldName = task.EmployeeTaskStatus.Name;
            task.EmployeeTaskStatusId = newStatus.Id;
            task.CompletedDate = newStatus.Name == TaskStatusNames.Completed ? task.CompletedDate ?? DateTime.UtcNow : null;
            task.UpdatedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.StatusChanged, $"Status changed from '{oldName}' to '{newStatus.Name}'.");
            if (task.CreatedByEmployeeId != Me)
            {
                if (newStatus.Name == TaskStatusNames.Completed)
                    await NotifyAsync(task, "Task Completed", $"The task '{task.Title}' has been completed.",
                        NotificationType.TaskCompleted, NotificationPriority.Normal, task.CreatedByEmployeeId);
                else
                    await NotifyAsync(task, "Task Status Updated", $"The task '{task.Title}' status has been changed to '{newStatus.Name}'.",
                        NotificationType.TaskUpdated, NotificationPriority.Low, task.CreatedByEmployeeId);
            }
            return (null, true);
        }

        // Adds worked hours: Actual goes up, Remaining goes down (never below 0); the timesheet records who logged what.
        public async Task<string?> LogTimeAsync(int taskId, decimal hours)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == taskId && !x.IsDeleted);
            if (task == null)
                return "Task not found.";
            if (hours < 0.25m || hours > 24)
                return "Log between 0.25 and 24 hours at a time.";
            if (Me <= 0)
                return "Only employees can log time.";

            task.ActualHours = (task.ActualHours ?? 0) + hours;
            if (task.RemainingHours.HasValue)
                task.RemainingHours = Math.Max(0, task.RemainingHours.Value - hours);
            task.UpdatedDate = DateTime.UtcNow;
            _db.TimeEntries.Add(new TimeEntry
            {
                CompanyId = task.CompanyId, EmployeeTaskId = task.Id, EmployeeId = Me,
                Hours = hours, WorkDate = _currentUser.Today
            });
            await _db.SaveChangesAsync();

            await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.TimeLogged, $"Logged {hours:0.##}h (total {task.ActualHours:0.##}h).");
            return null;
        }

        // Mentioned people get "You were mentioned"; the creator and assignee get the usual notice unless already mentioned.
        public async Task<string?> AddCommentAsync(TaskCommentVM vm)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == vm.TaskId && !x.IsDeleted);
            if (task == null)
                return "Task not found.";

            _db.TaskComments.Add(new TaskComment
            {
                CompanyId = task.CompanyId,
                EmployeeTaskId = task.Id,
                CreatedByEmployeeId = Me,
                Comment = vm.Comment,
                CreatedDate = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();

            var author = (await _db.Employees.FirstOrDefaultAsync(x => x.Id == Me))?.GetFullName();
            // Only real employees of this company (the company filter applies), never yourself.
            var mentioned = await _db.Employees.Where(x => vm.MentionedEmployeeIds.Contains(x.Id) && x.Id != Me).Select(x => x.Id).ToListAsync();
            if (mentioned.Count > 0)
                await NotifyAsync(task, "You were mentioned", $"{author} mentioned you in a comment on '{task.Title}': {vm.Comment}",
                    NotificationType.Mention, NotificationPriority.Normal, mentioned.ToArray());

            var recipients = new HashSet<int>();
            if (task.CreatedByEmployeeId != Me)
                recipients.Add(task.CreatedByEmployeeId);
            if (task.AssignedToEmployeeId is int assignee && assignee != Me)
                recipients.Add(assignee);
            recipients.ExceptWith(mentioned);
            if (recipients.Count > 0)
                await NotifyAsync(task, "New Comment", $"{author} commented on the task '{task.Title}'.",
                    NotificationType.CommentAdded, NotificationPriority.Normal, recipients.ToArray());
            return null;
        }

        // Done / total of everything under a task, at every level (an Epic counts its Features' Stories and Tasks too).
        // shortcut: loads every parent link of the company in one query; fine for thousands of tasks, cache it if it grows past that.
        public async Task<(int Done, int Total)> RollupAsync(int taskId)
        {
            var children = (await _db.EmployeeTasks.Where(x => !x.IsDeleted && x.ParentTaskId != null)
                    .Select(x => new { x.Id, Parent = x.ParentTaskId!.Value, Done = x.EmployeeTaskStatus.Name == TaskStatusNames.Completed })
                    .ToListAsync())
                .ToLookup(x => x.Parent);
            int done = 0, total = 0;
            var seen = new HashSet<int> { taskId };   // guards against loops in old data
            var queue = new Queue<int>(seen);
            while (queue.Count > 0)
                foreach (var child in children[queue.Dequeue()])
                    if (seen.Add(child.Id))
                    {
                        total++;
                        if (child.Done) done++;
                        queue.Enqueue(child.Id);
                    }
            return (done, total);
        }

        // Ids come from the form, so each must exist in this company (the company filter hides other companies' rows).
        // existing is the task as saved (null when creating).
        private async Task<string?> CheckReferencesAsync(EmployeeTaskDataVM vm, EmployeeTask? existing)
        {
            if (!await _db.Employees.AnyAsync(x => x.Id == vm.AssignedToEmployeeId))
                return "Choose someone from your company to assign the task to.";
            if (!await _db.TaskPriorities.AnyAsync(x => x.Id == vm.EmployeeTaskPriorityId))
                return "Choose a priority.";
            if (NullIfZero(vm.ProjectId) is int projectId && !await _db.Projects.AnyAsync(x => x.Id == projectId && !x.IsDeleted))
                return "That project wasn't found.";
            if (NullIfZero(vm.SprintId) is int sprintId && !await _db.Sprints.AnyAsync(x => x.Id == sprintId && !x.IsDeleted))
                return "That sprint wasn't found.";

            // Hierarchy rules only when the type or parent changes, so items saved before the rules can still be edited.
            bool hierarchyChanged = existing == null || existing.ParentTaskId != vm.ParentTaskId || existing.WorkItemType != vm.WorkItemType;
            if (vm.ParentTaskId is int parentId)
            {
                var parentType = await _db.EmployeeTasks.Where(x => x.Id == parentId && !x.IsDeleted)
                    .Select(x => (WorkItemType?)x.WorkItemType).FirstOrDefaultAsync();
                if (parentType == null)
                    return "That parent task wasn't found.";
                if (existing != null && await CreatesCycleAsync(existing.Id, parentId))
                    return "A task can't be placed under itself or one of its own sub-tasks.";
                if (hierarchyChanged && parentType.Value.Level() <= vm.WorkItemType.Level())
                    return $"A {vm.WorkItemType} can't go under a {parentType}. The order is Epic → Feature → Story or Bug → Task.";
            }
            if (existing != null && existing.WorkItemType != vm.WorkItemType)
            {
                var childTypes = await _db.EmployeeTasks.Where(x => x.ParentTaskId == existing.Id && !x.IsDeleted)
                    .Select(x => x.WorkItemType).Distinct().ToListAsync();
                if (childTypes.Any(t => t.Level() >= vm.WorkItemType.Level()))
                    return $"It has sub-items a {vm.WorkItemType} can't contain. Move them first, or keep the type.";
            }
            return null;
        }

        // True if making parentId the parent of taskId would put the task under itself.
        private async Task<bool> CreatesCycleAsync(int taskId, int? parentId)
        {
            for (int depth = 0; parentId.HasValue && depth < 100; depth++)
            {
                if (parentId == taskId)
                    return true;
                parentId = await _db.EmployeeTasks.Where(x => x.Id == parentId).Select(x => x.ParentTaskId).FirstOrDefaultAsync();
            }
            return false;
        }

        private Task<string?> PriorityNameAsync(int id) =>
            _db.TaskPriorities.Where(x => x.Id == id).Select(x => x.Name).FirstOrDefaultAsync();

        private Task NotifyAsync(EmployeeTask task, string title, string message, NotificationType type, NotificationPriority priority, params int[] employeeIds) =>
            _notifications.CreateNotificationAsync(new NotificationRequest
            {
                CompanyId = CompanyId,
                Title = title,
                Message = message,
                NotificationType = type,
                ReferenceType = ReferenceType.Task,
                ReferenceId = task.Id,
                Priority = priority,
                CreatedBy = Me
            }, employeeIds);

        private static int? NullIfZero(int? id) => id == 0 ? null : id;
    }
}
