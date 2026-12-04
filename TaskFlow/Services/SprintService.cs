using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.DTOs.Sprint;
using TaskFlow.Exceptions;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class SprintService : ISprintService
    {
        private readonly AppDbContext _context;
        private readonly IMapper _mapper;
        private readonly ICurrentUserServices _currentUserService;
        private readonly ITaskActivityService _activityService;
        private readonly IHubContext<LiveHub>? _hub;

        public SprintService(AppDbContext context, IMapper mapper, ICurrentUserServices currentUserService, ITaskActivityService activityService,
            IHubContext<LiveHub>? hub = null)
        {
            _context = context;
            _mapper = mapper;
            _currentUserService = currentUserService;
            _activityService = activityService;
            _hub = hub;
        }
        public async Task<List<SprintStatusResponse>> GetSprintStatusesAsync()
        {
            return await _context.SprintStatuses
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new SprintStatusResponse
                {
                    Id = x.Id,
                    Name = x.Name
                })
                .ToListAsync();
        }

        public async Task<SprintResponse?> GetByIdAsync(int sprintId)
        {
            var sprint = await _context.Sprints
                .AsNoTracking()
                .Include(x => x.Project)
                .Include(x => x.SprintStatus)
                .Include(x => x.Tasks).ThenInclude(t => t.EmployeeTaskStatus)
                .FirstOrDefaultAsync(x =>
                    x.Id == sprintId &&
                    !x.IsDeleted);

            if (sprint == null)
                return null;

            var response = _mapper.Map<SprintResponse>(sprint);

            response.ProjectName = sprint.Project.Name;
            response.SprintStatusName = sprint.SprintStatus.Name;
            response.BadgeColor = sprint.SprintStatus.BadgeColor;

            response.TotalTasks = sprint.Tasks.Count;

            response.CompletedTasks = sprint.Tasks.Count(t =>
                t.EmployeeTaskStatus.Name == "Completed");

            response.ProgressPercentage = response.TotalTasks == 0
                ? 0
                : Math.Round(
                    (decimal)response.CompletedTasks * 100 / response.TotalTasks,
                    2);

            return response;
        }

        public async Task<List<SprintListResponse>> GetByProjectAsync(int projectId)
        {
            var sprints = await _context.Sprints
                .AsNoTracking()
                .Where(x =>
                    x.ProjectId == projectId &&
                    !x.IsDeleted)
                .Include(x => x.SprintStatus)
                .Include(x => x.Tasks)
                    .ThenInclude(x => x.EmployeeTaskStatus)
                .OrderByDescending(x => x.StartDate)
                .ToListAsync();

            return sprints.Select(sprint =>
            {
                var completedTasks = sprint.Tasks.Count(t =>
                    t.EmployeeTaskStatus.Name == "Completed"); 
                var totalTasks = sprint.Tasks.Count;

                return new SprintListResponse
                {
                    Id = sprint.Id,
                    Name = sprint.Name,
                    Goal = sprint.Goal,
                    SprintStatusName = sprint.SprintStatus.Name,
                    BadgeColor = sprint.SprintStatus.BadgeColor,
                    StartDate = sprint.StartDate,
                    EndDate = sprint.EndDate,
                    TotalTasks = totalTasks,
                    CompletedTasks = completedTasks,
                    ProgressPercentage = totalTasks == 0
                        ? 0
                        : Math.Round((decimal)completedTasks * 100 / totalTasks, 2)
                };
            }).ToList();
        }
        public async Task<SprintResponse> CreateAsync(SprintRequest request)
        {
            await ValidateProjectExistsAsync(request.ProjectId);

            await ValidateSprintStatusAsync(request.SprintStatusId);

            ValidateSprintDates(request.StartDate, request.EndDate);

            await ValidateDuplicateSprintNameAsync(request.ProjectId, request.Name);

            await ValidateActiveSprintRuleAsync(request.ProjectId, request.SprintStatusId);

            var sprint = _mapper.Map<Sprint>(request);

            sprint.CompanyId = await _context.Projects.Where(p => p.Id == request.ProjectId).Select(p => p.CompanyId).SingleAsync();
            sprint.CreatedAt = DateTime.UtcNow;
            sprint.CreatedByEmployeeId = _currentUserService.EmployeeId;
            sprint.IsCompleted = false;
            sprint.IsDeleted = false;

            _context.Sprints.Add(sprint);

            await _context.SaveChangesAsync();

            return _mapper.Map<SprintResponse>(sprint);
        }

        private async Task<Project> ValidateProjectExistsAsync(int projectId)
        {
            var project = await _context.Projects
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == projectId && !x.IsDeleted);

            if (project == null)
                throw new ValidationException("The selected project does not exist.");

            return project;
        }

        private async Task<SprintStatus> ValidateSprintStatusAsync(int sprintStatusId)
        {
            var sprintStatus = await _context.SprintStatuses
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == sprintStatusId && x.IsActive);

            if (sprintStatus == null)
                throw new ValidationException("The selected sprint status does not exist.");

            return sprintStatus;
        }

        private void ValidateSprintDates(DateTime startDate, DateTime endDate)
        {
            if (endDate < startDate)
                throw new ValidationException("Sprint end date cannot be earlier than the start date.");
        }

        private async Task ValidateDuplicateSprintNameAsync(int projectId, string sprintName)
        {
            bool exists = await _context.Sprints
                .AnyAsync(x =>
                    !x.IsDeleted &&
                    x.ProjectId == projectId &&
                    x.Name == sprintName);

            if (exists)
                throw new ValidationException("A sprint with the same name already exists in this project.");
        }

        private async Task ValidateActiveSprintRuleAsync(int projectId, int sprintStatusId)
        {
            if (sprintStatusId != SprintStatusConstants.Active)
                return;

            bool activeSprintExists = await _context.Sprints
                .AnyAsync(x =>
                    !x.IsDeleted &&
                    x.ProjectId == projectId &&
                    x.SprintStatusId == SprintStatusConstants.Active);

            if (activeSprintExists)
                throw new ValidationException("Only one active sprint is allowed per project.");
        }

        private async Task<Sprint> ValidateSprintExistsAsync(int sprintId)
        {
            var sprint = await _context.Sprints
                .FirstOrDefaultAsync(x =>
                    x.Id == sprintId &&
                    !x.IsDeleted);

            if (sprint == null)
                throw new ValidationException("Sprint not found.");

            return sprint;
        }

        private async Task ValidateDuplicateSprintNameAsync(
    int projectId,
    string sprintName,
    int? sprintId = null)
        {
            bool exists = await _context.Sprints.AnyAsync(x =>
                !x.IsDeleted &&
                x.ProjectId == projectId &&
                x.Name == sprintName &&
                (!sprintId.HasValue || x.Id != sprintId.Value));

            if (exists)
                throw new ValidationException("A sprint with the same name already exists in this project.");
        }

        private async Task ValidateActiveSprintRuleAsync(
    int projectId,
    int sprintStatusId,
    int? sprintId = null)
        {
            if (sprintStatusId != SprintStatusConstants.Active)
                return;

            bool activeSprintExists = await _context.Sprints.AnyAsync(x =>
                !x.IsDeleted &&
                x.ProjectId == projectId &&
                x.SprintStatusId == SprintStatusConstants.Active &&
                (!sprintId.HasValue || x.Id != sprintId.Value));

            if (activeSprintExists)
                throw new ValidationException("Only one active sprint is allowed per project.");
        }

        public async Task UpdateAsync(int sprintId, SprintRequest request)
        {
            var sprint = await ValidateSprintExistsAsync(sprintId);

            await ValidateProjectExistsAsync(request.ProjectId);

            await ValidateSprintStatusAsync(request.SprintStatusId);

            ValidateSprintDates(request.StartDate, request.EndDate);

            await ValidateDuplicateSprintNameAsync(
                request.ProjectId,
                request.Name,
                sprintId);

            await ValidateActiveSprintRuleAsync(
                request.ProjectId,
                request.SprintStatusId,
                sprintId);

            if (request.SprintStatusId == SprintStatusConstants.Completed && sprint.SprintStatusId != SprintStatusConstants.Completed)
                throw new ValidationException("Use Complete Sprint on the sprint page to finish a sprint; it also moves unfinished tasks.");

            _mapper.Map(request, sprint);

            sprint.UpdatedAt = DateTime.UtcNow;
            sprint.UpdatedByEmployeeId = _currentUserService.EmployeeId;

            await _context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int sprintId)
        {
            var sprint = await ValidateSprintExistsAsync(sprintId);

            bool hasTasks = await _context.EmployeeTasks.AnyAsync(x =>
                x.SprintId == sprintId &&
                !x.IsDeleted);

            if (hasTasks)
                throw new ValidationException("The sprint cannot be deleted because it contains tasks.");

            sprint.IsDeleted = true;
            sprint.DeletedAt = DateTime.UtcNow;
            sprint.DeletedByEmployeeId = _currentUserService.EmployeeId;

            await _context.SaveChangesAsync();
        }

        public async Task StartAsync(int sprintId)
        {
            var sprint = await ValidateSprintExistsAsync(sprintId);

            if (sprint.SprintStatusId != SprintStatusConstants.Planning)
                throw new ValidationException("Only a sprint in Planning can be started.");

            await ValidateActiveSprintRuleAsync(sprint.ProjectId, SprintStatusConstants.Active, sprintId);

            sprint.SprintStatusId = SprintStatusConstants.Active;
            sprint.UpdatedAt = DateTime.UtcNow;
            sprint.UpdatedByEmployeeId = _currentUserService.EmployeeId;

            await _context.SaveChangesAsync();
        }

        // Unfinished tasks move to moveToSprintId (a Planning sprint of the same project), or back to the backlog when null.
        // Returns how many tasks were moved.
        public async Task<int> CompleteAsync(int sprintId, int? moveToSprintId)
        {
            var sprint = await ValidateSprintExistsAsync(sprintId);

            if (sprint.SprintStatusId != SprintStatusConstants.Active)
                throw new ValidationException("Only an active sprint can be completed.");

            if (moveToSprintId.HasValue && !await _context.Sprints.AnyAsync(x =>
                    x.Id == moveToSprintId.Value &&
                    x.ProjectId == sprint.ProjectId &&
                    x.SprintStatusId == SprintStatusConstants.Planning &&
                    !x.IsDeleted))
                throw new ValidationException("Unfinished tasks can only move to a sprint of this project that is still in Planning.");

            // Completed and cancelled tasks stay with the finished sprint.
            var unfinished = await _context.EmployeeTasks
                .Where(t => t.SprintId == sprintId && !t.IsDeleted &&
                            t.EmployeeTaskStatus.Name != TaskStatusNames.Completed && t.EmployeeTaskStatus.Name != TaskStatusNames.Cancelled)
                .ToListAsync();
            unfinished.ForEach(t => t.SprintId = moveToSprintId);

            sprint.SprintStatusId = SprintStatusConstants.Completed;
            sprint.IsCompleted = true;
            sprint.CompletedDate = DateTime.UtcNow;
            sprint.UpdatedAt = DateTime.UtcNow;
            sprint.UpdatedByEmployeeId = _currentUserService.EmployeeId;

            await _context.SaveChangesAsync();
            return unfinished.Count;
        }
        public async Task<SprintDetailsResponse?> GetDetailsAsync(int sprintId)
        {
            var sprint = await _context.Sprints
                .AsNoTracking()
                .Include(x => x.Project)
                    .ThenInclude(p => p.ProjectMembers)
                        .ThenInclude(m => m.Employee)
                .Include(x => x.Project)
                    .ThenInclude(p => p.Company)
                .Include(x => x.Tasks)
                    .ThenInclude(t => t.AssignedToEmployee)
                .Include(x => x.Tasks)
                    .ThenInclude(t => t.EmployeeTaskStatus)
                .Include(x => x.Tasks)
                    .ThenInclude(t => t.EmployeeTaskPriority)
                .Include(x => x.SprintStatus)
                .FirstOrDefaultAsync(x => x.Id == sprintId);

            if (sprint == null)
                return null;

            var response = _mapper.Map<SprintDetailsResponse>(sprint);

            // "Today" and day boundaries in the company's own time zone (CompletedDate is stored in UTC).
            var timeZone = Company.FindTimeZone(sprint.Project.Company.TimeZoneId);
            var companyToday = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, timeZone).Date;
            DateTime LocalDate(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, timeZone).Date;

            response.TotalTasks = sprint.Tasks.Count;

            response.CompletedTasks = sprint.Tasks.Count(t => t.EmployeeTaskStatus != null && t.EmployeeTaskStatus.Name == TaskStatusNames.Completed.ToString());

            response.RemainingTasks = response.TotalTasks - response.CompletedTasks;

            response.TodoTasks = sprint.Tasks.Count(t => t.EmployeeTaskStatus != null && t.EmployeeTaskStatus.Name == TaskStatusNames.Todo.ToString());

            response.OverdueTasks = sprint.Tasks.Count(x =>
                x.EmployeeTaskStatus != null && x.EmployeeTaskStatus.Name != TaskStatusNames.Completed.ToString() &&
                x.DueDate.HasValue &&
                x.DueDate.Value.Date < companyToday);

            response.ReviewTasks = sprint.Tasks.Count(t => t.EmployeeTaskStatus != null && t.EmployeeTaskStatus.Name == TaskStatusNames.Review.ToString());


            response.BlockedTasks = sprint.Tasks.Count(t => t.EmployeeTaskStatus != null && t.EmployeeTaskStatus.Name == TaskStatusNames.Blocked.ToString());

            response.InProgressTasks = response.TotalTasks - response.CompletedTasks - response.TodoTasks;

            response.ProgressPercentage = response.TotalTasks == 0 ? 0 : (int)Math.Round((double)response.CompletedTasks /response.TotalTasks * 100);

            bool IsDone(EmployeeTask t) => t.EmployeeTaskStatus?.Name == TaskStatusNames.Completed;
            response.TotalStoryPoints = sprint.Tasks.Sum(t => t.StoryPoints ?? 0);
            response.CompletedStoryPoints = sprint.Tasks.Where(IsDone).Sum(t => t.StoryPoints ?? 0);
            var openTasks = sprint.Tasks.Where(t => !IsDone(t) && t.EmployeeTaskStatus?.Name != TaskStatusNames.Cancelled).ToList();
            response.RemainingHours = openTasks.Sum(t => t.RemainingHours ?? 0);

            // Burndown from CompletedDate. Tasks moved out of the sprint (e.g. back to the backlog) aren't in this history.
            var scope = sprint.Tasks.Where(t => t.EmployeeTaskStatus?.Name != TaskStatusNames.Cancelled).ToList();
            bool usePoints = scope.Any(t => (t.StoryPoints ?? 0) > 0);
            decimal Work(EmployeeTask t) => usePoints ? t.StoryPoints ?? 0 : 1;
            response.BurndownUnit = usePoints ? "points" : "tasks";
            response.BurndownTotal = scope.Sum(Work);
            var lastDay = new[] { sprint.EndDate.Date, companyToday }.Min();
            for (var day = sprint.StartDate.Date; day <= lastDay; day = day.AddDays(1))
                response.Burndown.Add(scope.Where(t => t.CompletedDate == null || LocalDate(t.CompletedDate.Value) > day).Sum(Work));

            // Capacity for the rest of the sprint: each active member's daily hours × working days left.
            var from = companyToday > sprint.StartDate.Date ? companyToday : sprint.StartDate.Date;
            var weekend = sprint.Project.Company.Weekend.ToList(); // the company's own non-working days
            response.WorkingDaysLeft = sprint.IsCompleted ? 0 : Enumerable.Range(0, Math.Max(0, (sprint.EndDate.Date - from).Days + 1))
                .Count(d => !weekend.Contains(from.AddDays(d).DayOfWeek));
            response.Capacity = sprint.Project.ProjectMembers
                .Where(m => m.IsActive)
                .Select(m => new MemberCapacity(
                    m.Employee.FirstName + " " + m.Employee.LastName,
                    m.DailyCapacityHours * response.WorkingDaysLeft,
                    openTasks.Where(t => t.AssignedToEmployeeId == m.EmployeeId).Sum(t => t.RemainingHours ?? 0)))
                .ToList();

            var today = companyToday;

            response.TeamMembers = sprint.Project.ProjectMembers.Count;

            response.TotalDays = (sprint.EndDate.Date - sprint.StartDate.Date).Days + 1;

            response.DaysElapsed = Math.Min(response.TotalDays, Math.Max(0, (today - sprint.StartDate.Date).Days + 1));

            response.DaysRemaining = Math.Max(0, (sprint.EndDate.Date - today).Days);

            response.IsOverdue = !sprint.IsCompleted && today > sprint.EndDate.Date;
           
            response.Tasks = _mapper.Map<List<SprintTaskResponse>>(sprint.Tasks);

            return response;
        }


        //Sprint Planning
        public async Task<SprintPlanningResponse> GetSprintPlanningAsync(int sprintId)
        {
            var sprint = await _context.Sprints
                .AsNoTracking()
                .Include(x => x.Project)
                .FirstOrDefaultAsync(x => x.Id == sprintId && !x.IsDeleted);

            if (sprint == null)
                throw new ValidationException("Sprint not found.");

            var backlogTasks = await _context.EmployeeTasks
                .AsNoTracking()
                .Include(x => x.AssignedToEmployee)
                .Include(x => x.EmployeeTaskStatus)
                .Include(x => x.EmployeeTaskPriority)
                .Where(x =>
                    x.ProjectId == sprint.ProjectId &&
                    x.SprintId == null &&
                    !x.IsDeleted)
                .OrderBy(x => x.Title)
                .ToListAsync();

            var response = new SprintPlanningResponse
            {
                SprintId = sprint.Id,
                SprintName = sprint.Name,
                ProjectId = sprint.ProjectId,
                ProjectName = sprint.Project.Name,
                AvailableTasks = _mapper.Map<List<SprintPlanningTaskResponse>>(backlogTasks)
            };

            return response;
        }

        public async Task AssignTasksAsync(AssignTasksToSprintRequest request)
        {
            var sprint = await _context.Sprints
                .FirstOrDefaultAsync(x => x.Id == request.SprintId && !x.IsDeleted);

            if (sprint == null)
                throw new ValidationException("Sprint not found.");

            var tasks = await _context.EmployeeTasks
                .Where(x =>
                    request.TaskIds.Contains(x.Id) &&
                    x.ProjectId == sprint.ProjectId &&
                    x.SprintId == null &&
                    !x.IsDeleted)
                .ToListAsync();

            if (!tasks.Any())
                throw new ValidationException("No valid tasks were selected.");

            foreach (var task in tasks)
            {
                task.SprintId = sprint.Id;
            }

            await _context.SaveChangesAsync();
        }

        public async Task RemoveTaskFromSprintAsync(int taskId)
        {
            var task = await _context.EmployeeTasks
                .FirstOrDefaultAsync(x =>
                    x.Id == taskId &&
                    !x.IsDeleted);

            if (task == null)
                throw new ValidationException("Task not found.");

            if (task.SprintId == null)
                throw new ValidationException("Task is not assigned to any sprint.");

            task.SprintId = null;

            await _context.SaveChangesAsync();
        }

        public async Task<UpdateTaskStatusResponse> UpdateTaskStatusAsync(UpdateSprintTaskStatusRequest request)
        {
            var response = new UpdateTaskStatusResponse();

            var task = await _context.EmployeeTasks
                .Include(x => x.EmployeeTaskStatus)
                .FirstOrDefaultAsync(x =>
                    x.Id == request.TaskId &&
                    x.SprintId == request.SprintId);

            // The company filter limits this to the user's own statuses.
            var newStatus = await _context.EmployeeTaskStatus
                .FirstOrDefaultAsync(s => s.Id == request.StatusId && s.IsActive);

            if (task == null || newStatus == null)
            {
                response.Success = false;
                response.Message = task == null ? "Task not found." : "Status not found.";

                return response;
            }

            bool changed = task.EmployeeTaskStatusId != newStatus.Id;
            if (changed)
            {
                string oldStatusName = task.EmployeeTaskStatus.Name;
                task.EmployeeTaskStatusId = newStatus.Id;
                // Same rule as the task page: set when Completed, cleared if reopened.
                task.CompletedDate = newStatus.Name == TaskStatusNames.Completed ? task.CompletedDate ?? DateTime.UtcNow : null;

                await _context.SaveChangesAsync();

                // Same history entry the task page writes, so board moves show up in the task's activity.
                await _activityService.AddActivityAsync(task.Id, _currentUserService.EmployeeId,
                    TaskActivityTypes.StatusChanged, $"Status changed from '{oldStatusName}' to '{newStatus.Name}'.");
            }


            var tasks = await _context.EmployeeTasks
                .Where(x => x.SprintId == request.SprintId)
                .Include(a => a.EmployeeTaskStatus)
                .ToListAsync();


            response.TotalTasks = tasks.Count;

            response.CompletedTasks = tasks.Count(x =>
                x.EmployeeTaskStatus.Name == TaskStatusNames.Completed.ToString());


            response.RemainingTasks =
                response.TotalTasks - response.CompletedTasks;

            response.CompletedStoryPoints = tasks
                .Where(x => x.EmployeeTaskStatus.Name == TaskStatusNames.Completed)
                .Sum(x => x.StoryPoints ?? 0);
            response.RemainingHours = tasks
                .Where(x => x.EmployeeTaskStatus.Name != TaskStatusNames.Completed && x.EmployeeTaskStatus.Name != TaskStatusNames.Cancelled)
                .Sum(x => x.RemainingHours ?? 0);


            response.ProgressPercentage =
                response.TotalTasks == 0
                ? 0
                : (int)Math.Round(
                    (double)response.CompletedTasks /
                    response.TotalTasks * 100);


            response.Success = true;
            response.Message = "Task status updated successfully.";

            // Others viewing this sprint see the card move and the counters update.
            if (changed && _hub != null)
                await _hub.Clients.Group(LiveHub.CompanyGroup(task.CompanyId))
                    .SendAsync("taskStatus", new { taskId = task.Id, statusId = newStatus.Id, sprintId = request.SprintId, result = response });

            return response;
        }


    }
}
