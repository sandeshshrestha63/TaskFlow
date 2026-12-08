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
            var (fieldValues, fieldError) = await FieldValuesAsync(vm);
            if (fieldError != null)
                return fieldError;

            var defaultStatus = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(x => x.IsDefault && x.IsActive);
            if (defaultStatus == null)
                return "No default task status has been set up. Mark one as default under Task Status.";

            var task = new EmployeeTask
            {
                Title = vm.Title,
                Description = vm.Description ?? "", // a blank box arrives as null; the column doesn't allow null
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
                Labels = EmployeeTask.NormalizeLabels(vm.Labels),
                Repeat = vm.Repeat,
                FieldValues = fieldValues,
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
            var (fieldValues, fieldError) = await FieldValuesAsync(vm);
            if (fieldError != null)
                return fieldError;

            var oldAssignee = task.AssignedToEmployeeId;
            var oldPriorityId = task.EmployeeTaskPriorityId;
            var oldDueDate = task.DueDate;

            task.Title = vm.Title;
            task.Description = vm.Description ?? "";
            task.AssignedToEmployeeId = vm.AssignedToEmployeeId;
            task.EmployeeTaskPriorityId = vm.EmployeeTaskPriorityId;
            task.DueDate = vm.DueDate;
            task.EstimatedHours = vm.EstimatedHours;
            task.StoryPoints = vm.StoryPoints;
            task.RemainingHours = vm.RemainingHours;
            task.ParentTaskId = vm.ParentTaskId;
            task.WorkItemType = vm.WorkItemType;
            task.Labels = EmployeeTask.NormalizeLabels(vm.Labels);
            task.Repeat = vm.Repeat;
            task.FieldValues = fieldValues;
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
                    NotificationType.TaskUpdated, NotificationPriority.Normal, await WithWatchersAsync(task.Id, vm.AssignedToEmployeeId));
            if (oldPriorityId != vm.EmployeeTaskPriorityId)
            {
                var oldName = await PriorityNameAsync(oldPriorityId);
                var newName = await PriorityNameAsync(vm.EmployeeTaskPriorityId);
                await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.PriorityChanged, $"Priority changed from '{oldName}' to '{newName}'.");
                await NotifyAsync(task, "Task Priority Updated", $"The priority for '{task.Title}' has been changed from '{oldName}' to '{newName}'.",
                    NotificationType.TaskUpdated, NotificationPriority.Normal, await WithWatchersAsync(task.Id, vm.AssignedToEmployeeId));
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
            if (task.CompletedDate != null)
            {
                await NotifyUnblockedAsync(task);
                await RepeatAsync(task);
            }
            // The creator and anyone watching (never yourself).
            var told = await WithWatchersAsync(task.Id, task.CreatedByEmployeeId == Me ? Array.Empty<int>() : new[] { task.CreatedByEmployeeId });
            if (told.Length > 0)
            {
                if (newStatus.Name == TaskStatusNames.Completed)
                    await NotifyAsync(task, "Task Completed", $"The task '{task.Title}' has been completed.",
                        NotificationType.TaskCompleted, NotificationPriority.Normal, told);
                else
                    await NotifyAsync(task, "Task Status Updated", $"The task '{task.Title}' status has been changed to '{newStatus.Name}'.",
                        NotificationType.TaskUpdated, NotificationPriority.Low, told);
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
            recipients.UnionWith(await WithWatchersAsync(task.Id));
            recipients.ExceptWith(mentioned);
            if (recipients.Count > 0)
                await NotifyAsync(task, "New Comment", $"{author} commented on the task '{task.Title}'.",
                    NotificationType.CommentAdded, NotificationPriority.Normal, recipients.ToArray());
            return null;
        }

        // action: "add" (text = the new step), "toggle" or "remove" (index = position, text = that step's text as the page
        // showed it, so a list someone else just changed is refused instead of ticking the wrong step).
        public async Task<string?> ChecklistAsync(int taskId, string action, int index, string? text)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == taskId && !x.IsDeleted);
            if (task == null)
                return "Task not found.";
            var items = ChecklistItem.Parse(task.Checklist);
            text = text?.Trim();
            bool found = index >= 0 && index < items.Count && items[index].Text == text;
            switch (action)
            {
                case "add":
                    if (string.IsNullOrEmpty(text))
                        return "Write the step first.";
                    if (text.Length > 200)
                        return "Keep a step under 200 characters.";
                    if (items.Count >= 50)
                        return "A checklist can have up to 50 steps.";
                    items.Add(new ChecklistItem(text, false));
                    break;
                case "toggle" when found:
                    items[index] = items[index] with { Done = !items[index].Done };
                    break;
                case "remove" when found:
                    items.RemoveAt(index);
                    break;
                default:
                    return "The checklist changed in the meantime; it's been reloaded.";
            }
            task.Checklist = ChecklistItem.Serialize(items);
            task.UpdatedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return null;
        }

        // taskId waits on blockerId. Refused when it would make tasks wait on each other (directly or through others).
        public async Task<string?> AddBlockerAsync(int taskId, int blockerId)
        {
            if (taskId == blockerId)
                return "A task can't wait on itself.";
            // The company filter hides other companies' tasks, so both must be found here.
            var tasks = await _db.EmployeeTasks.Where(x => (x.Id == taskId || x.Id == blockerId) && !x.IsDeleted).ToListAsync();
            var task = tasks.FirstOrDefault(x => x.Id == taskId);
            var blocker = tasks.FirstOrDefault(x => x.Id == blockerId);
            if (task == null || blocker == null)
                return "Task not found.";
            if (await _db.TaskDependencies.AnyAsync(d => d.TaskId == taskId && d.BlockedByTaskId == blockerId))
                return null;
            if (await WaitsOnAsync(blockerId, taskId))
                return $"'{blocker.Title}' already waits on this task, so this one can't wait on it.";

            _db.TaskDependencies.Add(new TaskDependency { CompanyId = task.CompanyId, TaskId = taskId, BlockedByTaskId = blockerId });
            await _db.SaveChangesAsync();
            await _activity.AddActivityAsync(taskId, Me, TaskActivityTypes.Updated, $"Now waits on '{blocker.Title}'.");
            return null;
        }

        public async Task<string?> RemoveBlockerAsync(int taskId, int blockerId)
        {
            var link = await _db.TaskDependencies.Include(d => d.BlockedByTask).FirstOrDefaultAsync(d => d.TaskId == taskId && d.BlockedByTaskId == blockerId);
            if (link == null)
                return "That link wasn't found.";
            _db.TaskDependencies.Remove(link);
            await _db.SaveChangesAsync();
            await _activity.AddActivityAsync(taskId, Me, TaskActivityTypes.Updated, $"No longer waits on '{link.BlockedByTask.Title}'.");
            return null;
        }

        // A repeating task was just completed: create the next one, due one interval after this one's due date (or after
        // today when it had none), and never already overdue. "Every working day" skips the company's weekend days.
        // The repeat moves to the new task, so reopening and completing this one again doesn't create another.
        private async Task RepeatAsync(EmployeeTask done)
        {
            if (done.Repeat == Repeat.None)
                return;
            var defaultStatus = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(x => x.IsDefault && x.IsActive);
            if (defaultStatus == null)
                return;
            var weekend = (await _db.Companies.Where(c => c.Id == done.CompanyId).Select(c => c.WeekendDays).FirstAsync())
                .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Enum.Parse<DayOfWeek>).ToList();
            DateTime Next(DateTime d) => done.Repeat switch
            {
                Repeat.Daily => d.AddDays(1),
                Repeat.Weekly => d.AddDays(7),
                Repeat.Fortnightly => d.AddDays(14),
                // Month-end tasks stay at month end (Jan 31 → Feb 28 → Mar 31), instead of drifting to the 28th for good.
                _ => d.Day == DateTime.DaysInMonth(d.Year, d.Month) ? new DateTime(d.Year, d.Month, 1).AddMonths(2).AddDays(-1) : d.AddMonths(1)
            };
            var today = _currentUser.Today;
            var due = Next((done.DueDate ?? today).Date);
            while (due < today)
                due = Next(due);
            if (done.Repeat == Repeat.Daily)
                while (weekend.Contains(due.DayOfWeek) && weekend.Count < 7)
                    due = due.AddDays(1);

            // Stays in its sprint while that sprint is still open; otherwise it goes to the backlog.
            bool sprintOpen = done.SprintId is int sprintId && await _db.Sprints.AnyAsync(s => s.Id == sprintId && !s.IsCompleted && !s.IsDeleted);
            var next = new EmployeeTask
            {
                Title = done.Title, Description = done.Description, CompanyId = done.CompanyId, ProjectId = done.ProjectId,
                SprintId = sprintOpen ? done.SprintId : null, ParentTaskId = done.ParentTaskId, WorkItemType = done.WorkItemType,
                CreatedByEmployeeId = done.CreatedByEmployeeId, AssignedToEmployeeId = done.AssignedToEmployeeId,
                EmployeeTaskPriorityId = done.EmployeeTaskPriorityId, EmployeeTaskStatusId = defaultStatus.Id,
                DueDate = due, EstimatedHours = done.EstimatedHours, StoryPoints = done.StoryPoints, RemainingHours = done.EstimatedHours,
                Labels = done.Labels, Repeat = done.Repeat, FieldValues = done.FieldValues,
                Checklist = ChecklistItem.Serialize(ChecklistItem.Parse(done.Checklist).Select(i => i with { Done = false }).ToList()),
                CreatedDate = DateTime.UtcNow
            };
            done.Repeat = Repeat.None;
            _db.EmployeeTasks.Add(next);
            await _db.SaveChangesAsync();

            await _activity.AddActivityAsync(next.Id, Me, TaskActivityTypes.Created, $"Created automatically: this task repeats, and the previous one was completed.");
            if (next.AssignedToEmployeeId is int assignee && assignee != Me)
                await NotifyAsync(next, "Repeating task created", $"'{next.Title}' is back, due {due:ddd dd MMM}.",
                    NotificationType.TaskAssigned, NotificationPriority.Normal, assignee);
        }

        // Saves the task and everything under it (every level) as a template. Parents come before their children.
        public async Task<string?> SaveAsTemplateAsync(int taskId, string? name)
        {
            name = name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100)
                return "Give the template a name (up to 100 characters).";
            var all = await _db.EmployeeTasks.Where(x => !x.IsDeleted).Select(x => new
            {
                x.Id, x.ParentTaskId, x.Title, x.Description, x.WorkItemType, x.Labels, x.Checklist, x.EstimatedHours, x.StoryPoints
            }).ToListAsync();
            var root = all.FirstOrDefault(x => x.Id == taskId);
            if (root == null)
                return "Task not found.";
            var children = all.Where(x => x.ParentTaskId != null).ToLookup(x => x.ParentTaskId!.Value);
            var items = new List<TemplateItem>();
            var queue = new Queue<(int Id, int Parent)>(new[] { (root.Id, -1) });
            var seen = new HashSet<int>();
            while (queue.Count > 0 && items.Count < 200)
            {
                var (id, parent) = queue.Dequeue();
                if (!seen.Add(id))
                    continue;   // guards against loops in old data
                var t = all.First(x => x.Id == id);
                var unticked = ChecklistItem.Serialize(ChecklistItem.Parse(t.Checklist).Select(i => i with { Done = false }).ToList());
                items.Add(new TemplateItem(t.Title, t.Description, t.WorkItemType, t.Labels, unticked, t.EstimatedHours, t.StoryPoints, parent));
                int index = items.Count - 1;
                foreach (var child in children[id].OrderBy(c => c.Title))
                    queue.Enqueue((child.Id, index));
            }
            _db.TaskTemplates.Add(new TaskTemplate
            {
                CompanyId = CompanyId, Name = name, CreatedDate = DateTime.UtcNow,
                Items = System.Text.Json.JsonSerializer.Serialize(items)
            });
            await _db.SaveChangesAsync();
            return null;
        }

        // Creates every task of a template in a project's backlog, assigned to one person, keeping the parent/child tree.
        // Returns an error, or null and how many tasks were created.
        public async Task<(string? Error, int Created)> CreateFromTemplateAsync(int templateId, int projectId, int assigneeId)
        {
            var template = await _db.TaskTemplates.FirstOrDefaultAsync(t => t.Id == templateId);
            if (template == null)
                return ("Template not found.", 0);
            // The company filter hides other companies' projects and people.
            if (!await _db.Projects.AnyAsync(p => p.Id == projectId && !p.IsDeleted))
                return ("Choose a project.", 0);
            if (!await _db.Employees.AnyAsync(e => e.Id == assigneeId))
                return ("Choose someone from your company to assign the tasks to.", 0);
            var status = await _db.EmployeeTaskStatus.FirstOrDefaultAsync(x => x.IsDefault && x.IsActive);
            var priority = await _db.TaskPriorities.Where(x => x.IsActive).OrderByDescending(x => x.IsDefault).ThenBy(x => x.DisplayOrder).FirstOrDefaultAsync();
            if (status == null || priority == null)
                return ("Set up a default task status and priority first.", 0);

            var created = new List<EmployeeTask>();
            foreach (var item in template.ItemList())
            {
                var task = new EmployeeTask
                {
                    Title = item.Title, Description = item.Description ?? "", WorkItemType = item.Type, Labels = item.Labels, Checklist = item.Checklist,
                    EstimatedHours = item.EstimatedHours, RemainingHours = item.EstimatedHours, StoryPoints = item.StoryPoints,
                    CompanyId = CompanyId, ProjectId = projectId, CreatedByEmployeeId = Me, AssignedToEmployeeId = assigneeId,
                    EmployeeTaskStatusId = status.Id, EmployeeTaskPriorityId = priority.Id, CreatedDate = DateTime.UtcNow,
                    ParentTask = item.Parent >= 0 && item.Parent < created.Count ? created[item.Parent] : null
                };
                created.Add(task);
                _db.EmployeeTasks.Add(task);
            }
            await _db.SaveChangesAsync();

            foreach (var task in created)
                await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.Created, $"Created from the template '{template.Name}'.");
            if (created.Count > 0 && assigneeId != Me)
                await NotifyAsync(created[0], "Tasks assigned to you", $"{created.Count} task(s) from the template '{template.Name}' were assigned to you, starting with '{created[0].Title}'.",
                    NotificationType.TaskAssigned, NotificationPriority.Normal, assigneeId);
            return (null, created.Count);
        }

        // Task list "with selected": status, assignee and labels for many tasks at once. Status goes through ChangeStatusAsync,
        // so completion dates, notifications, unblocking and repeating tasks behave exactly as for one task.
        public async Task<(string? Error, int Changed)> BulkUpdateAsync(IReadOnlyCollection<int> ids, int? statusId, int? assigneeId, string? addLabel, string? removeLabel)
        {
            if (ids.Count == 0)
                return ("Tick the tasks you want to change first.", 0);
            if (ids.Count > 200)
                return ("Change up to 200 tasks at a time.", 0);
            var add = EmployeeTask.LabelList(EmployeeTask.NormalizeLabels(addLabel));
            var remove = EmployeeTask.LabelList(EmployeeTask.NormalizeLabels(removeLabel));
            if (statusId == null && assigneeId == null && add.Length == 0 && remove.Length == 0)
                return ("Choose what to change.", 0);
            if (assigneeId is int a && !await _db.Employees.AnyAsync(e => e.Id == a))
                return ("Choose someone from your company to assign the tasks to.", 0);

            int changed = 0;
            foreach (var task in await _db.EmployeeTasks.Where(t => ids.Contains(t.Id) && !t.IsDeleted).ToListAsync())
            {
                bool any = false;
                if (statusId is int status)
                {
                    var (error, statusChanged) = await ChangeStatusAsync(task.Id, status);
                    if (error != null)
                        return (error, changed);
                    any |= statusChanged;
                }
                if (assigneeId is int assignee && task.AssignedToEmployeeId != assignee)
                {
                    task.AssignedToEmployeeId = assignee;
                    task.UpdatedDate = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                    await _activity.AddActivityAsync(task.Id, Me, TaskActivityTypes.Assigned, "Task assignment was changed.");
                    if (assignee != Me)
                        await NotifyAsync(task, "Task Reassigned", $"You have been assigned the task '{task.Title}'.",
                            NotificationType.TaskAssigned, NotificationPriority.High, assignee);
                    any = true;
                }
                var labels = EmployeeTask.NormalizeLabels(string.Join(",", EmployeeTask.LabelList(task.Labels).Except(remove).Concat(add)));
                if (labels != task.Labels)
                {
                    task.Labels = labels;
                    task.UpdatedDate = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                    any = true;
                }
                if (any)
                    changed++;
            }
            return (null, changed);
        }

        // Timer: one per person. Starting on a task stops (and logs) any timer already running.
        public async Task<string?> StartTimerAsync(int taskId)
        {
            var me = await _db.Employees.FirstOrDefaultAsync(e => e.Id == Me);
            if (me == null)
                return "Only employees can time their work.";
            if (!await _db.EmployeeTasks.AnyAsync(t => t.Id == taskId && !t.IsDeleted))
                return "Task not found.";
            if (me.TimerTaskId == taskId)
                return null;
            if (me.TimerTaskId != null && (await StopTimerAsync()).Error is string error)
                return error;
            me.TimerTaskId = taskId;
            me.TimerStartedUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return null;
        }

        // Stops my timer and logs the time on its task (LogTimeAsync), rounded to the nearest quarter hour.
        // Under 5 minutes logs nothing; over 12 hours (left running?) logs nothing and says so.
        public async Task<(string? Error, decimal Logged, int? TaskId)> StopTimerAsync()
        {
            var me = await _db.Employees.FirstOrDefaultAsync(e => e.Id == Me);
            if (me?.TimerTaskId is not int taskId || me.TimerStartedUtc is not DateTime started)
                return ("No timer is running.", 0, null);
            var elapsed = DateTime.UtcNow - started;
            me.TimerTaskId = null;
            me.TimerStartedUtc = null;
            await _db.SaveChangesAsync();

            if (elapsed.TotalHours > 12)
                return ($"The timer ran for {elapsed.TotalHours:0} hours, so nothing was logged. Log the real time with \"Log time\".", 0, taskId);
            if (elapsed.TotalMinutes < 5)
                return (null, 0, taskId);
            var hours = Math.Max(0.25m, Math.Round((decimal)elapsed.TotalHours * 4, MidpointRounding.AwayFromZero) / 4);
            return (await LogTimeAsync(taskId, hours), hours, taskId);
        }

        // Start or stop watching a task. Watching = getting its general updates (see WithWatchersAsync).
        public async Task<string?> ToggleWatchAsync(int taskId)
        {
            if (Me <= 0)
                return "Only employees can watch tasks.";
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x => x.Id == taskId && !x.IsDeleted);
            if (task == null)
                return "Task not found.";
            var watch = await _db.TaskWatchers.FirstOrDefaultAsync(w => w.TaskId == taskId && w.EmployeeId == Me);
            if (watch != null)
                _db.TaskWatchers.Remove(watch);
            else
                _db.TaskWatchers.Add(new TaskWatcher { CompanyId = task.CompanyId, TaskId = taskId, EmployeeId = Me });
            await _db.SaveChangesAsync();
            return null;
        }

        // `always` plus everyone watching the task, minus yourself (you don't need telling what you just did).
        // `always` is kept as given, so existing notices behave as before.
        private async Task<int[]> WithWatchersAsync(int taskId, params int[] always) =>
            always.Union((await _db.TaskWatchers.Where(w => w.TaskId == taskId).Select(w => w.EmployeeId).ToListAsync()).Where(id => id != Me))
                .ToArray();

        // For each task that waits on unfinished work: "API (In progress), Database (Pending)". Tasks not waiting are left out,
        // so ContainsKey = blocked. Used by the task list and the sprint board for the 🔒 and its tooltip.
        public static async Task<Dictionary<int, string>> WaitingOnAsync(AppDbContext db, ICollection<int> taskIds) =>
            (await db.TaskDependencies
                .Where(d => taskIds.Contains(d.TaskId) && !d.BlockedByTask.IsDeleted && d.BlockedByTask.CompletedDate == null)
                .OrderBy(d => d.BlockedByTask.Title)
                .Select(d => new { d.TaskId, d.BlockedByTask.Title, Status = d.BlockedByTask.EmployeeTaskStatus.Name })
                .ToListAsync())
            .GroupBy(d => d.TaskId)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(d => $"{d.Title} ({d.Status})")));

        // True when `from` waits on `target`, directly or through other tasks.
        // shortcut: loads every link of the company in one query; fine for thousands of links, walk in SQL if it grows past that.
        private async Task<bool> WaitsOnAsync(int from, int target)
        {
            var links = (await _db.TaskDependencies.Select(d => new { d.TaskId, d.BlockedByTaskId }).ToListAsync())
                .ToLookup(d => d.TaskId, d => d.BlockedByTaskId);
            var seen = new HashSet<int> { from };
            var queue = new Queue<int>(seen);
            while (queue.Count > 0)
                foreach (var next in links[queue.Dequeue()])
                {
                    if (next == target)
                        return true;
                    if (seen.Add(next))
                        queue.Enqueue(next);
                }
            return false;
        }

        // Tasks that were waiting only on `done` can start now: tell their assignees.
        private async Task NotifyUnblockedAsync(EmployeeTask done)
        {
            var freed = await _db.TaskDependencies
                .Where(d => d.BlockedByTaskId == done.Id && !d.Task.IsDeleted && d.Task.CompletedDate == null)
                .Select(d => d.Task)
                .Where(t => !t.BlockedBy.Any(b => b.BlockedByTaskId != done.Id && !b.BlockedByTask.IsDeleted && b.BlockedByTask.CompletedDate == null))
                .ToListAsync();
            foreach (var task in freed)
                if (task.AssignedToEmployeeId is int assignee && assignee != Me)
                    await NotifyAsync(task, "Task unblocked", $"'{task.Title}' is ready to start: '{done.Title}' is done.",
                        NotificationType.TaskUpdated, NotificationPriority.Normal, assignee);
        }

        // Done / total of everything under a task, at every level (an Epic counts its Features' Stories and Tasks too).
        // shortcut: loads every parent link of the company in one query; fine for thousands of tasks, cache it if it grows past that.
        public async Task<(int Done, int Total)> RollupAsync(int taskId)
        {
            var children = (await _db.EmployeeTasks.Where(x => !x.IsDeleted && x.ParentTaskId != null)
                    .Select(x => new { x.Id, Parent = x.ParentTaskId!.Value, Done = x.EmployeeTaskStatus.Name == TaskStatusNames.Completed })
                    .ToListAsync())
                .ToLookup(x => x.Parent, x => (x.Id, x.Done));
            return Rollup(children, taskId);
        }

        // Done / total under taskId, given each parent's children (also used by the project roadmap).
        public static (int Done, int Total) Rollup(ILookup<int, (int Id, bool Done)> children, int taskId)
        {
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

        // The company's custom field values from the form, checked (TaskField.Values).
        private async Task<(string? Json, string? Error)> FieldValuesAsync(EmployeeTaskDataVM vm) =>
            TaskField.Values(TaskField.Parse(await _db.Companies.Where(c => c.Id == CompanyId).Select(c => c.TaskFields).FirstOrDefaultAsync()), vm.Fields);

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
