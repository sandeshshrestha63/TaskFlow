using AutoMapper;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.Constants;
using TaskFlow.DTOs.Project;
using TaskFlow.DTOs.Sprint;
using TaskFlow.Exceptions;
using TaskFlow.Extensions;
using TaskFlow.Interfaces;
using TaskFlow.Models;

namespace TaskFlow.Services
{
    public class ProjectService : IProjectService
    {
        private readonly AppDbContext _db;
        private readonly IMapper _mapper;
        private readonly ITaskActivityService _activityService;
        private readonly IDateTimeService _dateTimeService;

        public ProjectService(AppDbContext db, IMapper mapper, ITaskActivityService activityService, IDateTimeService dateTimeService)
        {
            _db = db;
            _mapper = mapper;
            _activityService = activityService;
            _dateTimeService = dateTimeService;
        }

        public async Task<List<ProjectListResponse>> GetProjectsAsync(ProjectListRequest request)
        {
            var query = _db.Projects.AsNoTracking()
                                        .Include(x => x.ProjectStatus)
                                        .Include(x => x.ProjectPriority)
                                        .Include(x => x.CreatedByEmployee)
                                            .Where(x => x.CompanyId == request.CompanyId && !x.IsDeleted);

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                var search = request.Search.Trim();

                query = query.Where(x => x.Name.Contains(search));
            }

            if (request.StatusId.HasValue)
            {
                query = query.Where(x => x.ProjectStatusId == request.StatusId.Value);
            }

            if (request.PriorityId.HasValue)
            {
                query = query.Where(x => x.ProjectPriorityId == request.PriorityId.Value);
            }

            var projects = await query.OrderByDescending(x => x.CreatedDate)
                .Select(x => new ProjectListResponse
                {
                    Id = x.Id,
                    Name = x.Name,
                    Description = x.Description,
                    StatusName = x.ProjectStatus.Name,
                    PriorityName = x.ProjectPriority.Name,
                    StartDate = x.StartDate,
                    TargetEndDate = x.TargetEndDate,
                    CreatedByName = x.CreatedByEmployee.GetFullName()
                })
                .ToListAsync();

            return projects;
        }
        public async Task<int> CreateProjectAsync(ProjectCreateRequest request)
        {
            // Get the company's default project status
            var defaultStatus = await _db.ProjectStatus.FirstOrDefaultAsync(x => x.IsDefault && x.IsActive);

            if (defaultStatus == null)
            {
                throw new ValidationException("No default project status has been configured.");
            }

            var project = _mapper.Map<Project>(request);

            project.ProjectStatusId = defaultStatus.Id;
            project.CreatedDate = DateTime.UtcNow;
            project.UpdatedDate = null;
            project.IsDeleted = false;

            _db.Projects.Add(project);
            await _db.SaveChangesAsync();

            return project.Id;
        }

        public async Task<ProjectDetailsResponse> GetProjectDetailsAsync(int projectId)
        {
            var project = await _db.Projects
                .Include(x => x.ProjectStatus)
                .Include(x => x.ProjectPriority)
                .Include(x => x.CreatedByEmployee)
                .Include(x => x.ProjectMembers.Where(a => a.IsActive))
                    .ThenInclude(pm => pm.Employee)
                .Include(x => x.ProjectMembers.Where(a => a.IsActive))
                    .ThenInclude(pm => pm.ProjectRole)
                .FirstOrDefaultAsync(x => x.Id == projectId && !x.IsDeleted);

            if (project == null)
            {
                throw new ValidationException("The requested project could not be found.");
            }

            var response = _mapper.Map<ProjectDetailsResponse>(project);

            response.MemberCount = response.Members.Count;

            var tasks = _db.EmployeeTasks.Where(t => t.ProjectId == projectId && !t.IsDeleted);
            response.TaskCount = await tasks.CountAsync();
            // "Completed" by status name, the same rule the sprint progress uses.
            var completed = await tasks.CountAsync(t => t.EmployeeTaskStatus.Name == "Completed");
            response.ProgressPercentage = response.TaskCount == 0 ? 0 : Math.Round((decimal)completed * 100 / response.TaskCount, 2);
            response.ActiveSprintCount = await _db.Sprints.CountAsync(s =>
                s.ProjectId == projectId && !s.IsDeleted && s.SprintStatusId == SprintStatusConstants.Active);

            response.Velocity = (await _db.Sprints
                .Where(s => s.ProjectId == projectId && !s.IsDeleted && s.IsCompleted)
                .OrderByDescending(s => s.CompletedDate).Take(6)
                .Select(s => new
                {
                    s.Name,
                    s.CompletedDate,
                    Points = s.Tasks.Where(t => !t.IsDeleted && t.EmployeeTaskStatus.Name == TaskStatusNames.Completed)
                                    .Sum(t => t.StoryPoints ?? 0)
                })
                .ToListAsync())
                .OrderBy(s => s.CompletedDate)
                .Select(s => new KeyValuePair<string, decimal>(s.Name, s.Points))
                .ToList();

            return response;
        }
        public async Task<Project> GetProjectByIdAsync(int projectId, int companyId)
        {
            var project = await _db.Projects
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == projectId &&
                    x.CompanyId == companyId &&
                    !x.IsDeleted);

            if (project == null)
            {
                throw new ValidationException("Project not found.");
            }

            return project;
        }

        public async Task UpdateProjectAsync(ProjectCreateRequest request)
        {
            var project = await _db.Projects.FirstOrDefaultAsync(x => x.Id == request.Id && x.CompanyId == request.CompanyId && !x.IsDeleted);

            if (project == null)
            {
                throw new ValidationException("Project not found.");
            }

            project.Name = request.Name;
            project.Description = request.Description;
            project.ProjectPriorityId = request.ProjectPriorityId;
            project.StartDate = request.StartDate;
            project.TargetEndDate = request.TargetEndDate;
            project.UpdatedDate = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }
        public async Task DeleteProjectAsync(int projectId, int companyId)
        {
            var project = await _db.Projects.FirstOrDefaultAsync(x => x.Id == projectId && x.CompanyId == companyId && !x.IsDeleted);

            if (project == null)
            {
                throw new ValidationException("Project not found.");
            }

            project.IsDeleted = true;
            project.UpdatedDate = DateTime.UtcNow;

            await _db.SaveChangesAsync();
        }

        // Moves a backlog task one place up or down and renumbers the backlog, so the order is explicit from then on.
        // Returns the task's project id.
        public async Task<int> MoveBacklogTaskAsync(int taskId, bool up)
        {
            var task = await _db.EmployeeTasks.FirstOrDefaultAsync(x =>
                    x.Id == taskId && x.SprintId == null && x.ProjectId != null && !x.IsDeleted)
                ?? throw new ValidationException("Task not found in a backlog.");

            var backlog = await _db.EmployeeTasks
                .Where(x => x.ProjectId == task.ProjectId && x.SprintId == null && !x.IsDeleted)
                .OrderBy(x => x.BacklogOrder).ThenByDescending(x => x.CreatedDate)
                .ToListAsync();

            // The backlog is shown as a tree, so a task moves among its siblings (same parent), not past its parent.
            var ids = backlog.Select(x => x.Id).ToHashSet();
            var siblings = backlog.Where(x => ParentInBacklog(x, ids) == ParentInBacklog(task, ids)).ToList();
            int i = siblings.IndexOf(task), j = up ? i - 1 : i + 1;
            if (j >= 0 && j < siblings.Count)
            {
                for (int k = 0; k < backlog.Count; k++)
                    backlog[k].BacklogOrder = k;   // explicit, distinct order from now on
                (siblings[i].BacklogOrder, siblings[j].BacklogOrder) = (siblings[j].BacklogOrder, siblings[i].BacklogOrder);
                await _db.SaveChangesAsync();
            }
            return task.ProjectId!.Value;
        }

        // A task's parent if that parent is also in this backlog, else 0 (top level, e.g. when the parent is in a sprint).
        private static int ParentInBacklog(EmployeeTask task, HashSet<int> backlogIds) =>
            task.ParentTaskId is int parent && backlogIds.Contains(parent) ? parent : 0;

        // Backlog as a tree: Epics, then their Features, Stories/Bugs and Tasks, each level in backlog order.
        private static List<(EmployeeTask Task, int Depth, bool First, bool Last)> AsTree(List<EmployeeTask> backlog)
        {
            var ids = backlog.Select(x => x.Id).ToHashSet();
            var children = backlog.ToLookup(x => ParentInBacklog(x, ids));
            var result = new List<(EmployeeTask, int, bool, bool)>();
            var seen = new HashSet<int>();
            void Walk(int parent, int depth)
            {
                var level = children[parent].ToList();
                for (int i = 0; i < level.Count; i++)
                    if (seen.Add(level[i].Id))
                    {
                        result.Add((level[i], depth, i == 0, i == level.Count - 1));
                        Walk(level[i].Id, depth + 1);
                    }
            }
            Walk(0, 0);
            // Tasks caught in a parent loop (old data) never reach the top level; list them anyway.
            foreach (var t in backlog.Where(t => seen.Add(t.Id)))
                result.Add((t, 0, true, true));
            return result;
        }

        public async Task<ProjectBacklogResponse> GetProjectBacklogAsync(int projectId)
        {
            var project = await _db.Projects.AsNoTracking().FirstOrDefaultAsync(x => x.Id == projectId && !x.IsDeleted);

            if (project == null)
                throw new ValidationException("Project not found.");


            var tasks = await _db.EmployeeTasks.AsNoTracking()
                                    .Where(x => x.ProjectId == projectId && x.SprintId == null && !x.IsDeleted)
                                    .Include(x => x.EmployeeTaskStatus)
                                    .Include(x => x.EmployeeTaskPriority)
                                    .Include(x => x.AssignedToEmployee)
                                    .OrderBy(x => x.BacklogOrder).ThenByDescending(x => x.CreatedDate)
                                    .ToListAsync();
            var sprints = await _db.Sprints.AsNoTracking()
                                    .Where(x => x.ProjectId == projectId && !x.IsDeleted && !x.IsCompleted)
                                    .OrderBy(x => x.StartDate)
                                    .Select(x => new SprintSelectionResponse
                                    {
                                        Id = x.Id,
                                        Name = x.Name
                                    })
                                    .ToListAsync();

            return new ProjectBacklogResponse
            {
                ProjectId = project.Id,

                ProjectName = project.Name,

                AvailableSprints = sprints,

                Tasks = AsTree(tasks).Select(node => { var x = node.Task; return new ProjectBacklogTaskResponse
                {
                    WorkItemType = x.WorkItemType,
                    Depth = node.Depth,
                    CanMoveUp = !node.First,
                    CanMoveDown = !node.Last,
                    Id = x.Id,

                    Title = x.Title,

                    Description = x.Description,


                    TaskStatusId = x.EmployeeTaskStatusId,

                    StatusName = x.EmployeeTaskStatus != null
                        ? x.EmployeeTaskStatus.Name
                        : string.Empty,


                    PriorityId = x.EmployeeTaskPriorityId,

                    PriorityName = x.EmployeeTaskPriority != null
                        ? x.EmployeeTaskPriority.Name
                        : string.Empty,


                    AssignedEmployeeId = x.AssignedToEmployeeId,

                    AssignedEmployeeName =
                        x.AssignedToEmployee != null
                            ? x.AssignedToEmployee.GetFullName()
                            : "Unassigned",
                   

                    DueDate = x.DueDate,

                    CreatedAt = x.CreatedDate

                }; }).ToList()
            };
        }

        public async Task AssignTaskToSprintAsync(AssignBacklogTaskRequest request)
        {
            var task = await _db.EmployeeTasks
                .FirstOrDefaultAsync(x =>
                    x.Id == request.TaskId &&
                    !x.IsDeleted);


            if (task == null)
                throw new ValidationException("Task not found.");


            if (task.SprintId != null)
                throw new ValidationException("Task already belongs to a sprint.");


            var sprint = await _db.Sprints
                .FirstOrDefaultAsync(x =>
                    x.Id == request.SprintId &&
                    !x.IsDeleted);


            if (sprint == null)
                throw new ValidationException("Sprint not found.");


            if (sprint.ProjectId != task.ProjectId)
                throw new ValidationException(
                    "Task and sprint must belong to the same project.");


            task.SprintId = sprint.Id;


            await _db.SaveChangesAsync();
        }

        public async Task<int> GetProjectIdByTaskAsync(int taskId)
        {
            return (int) await _db.EmployeeTasks.AsNoTracking()
                .Where(x => x.Id == taskId)
                .Select(x => x.ProjectId)
                .FirstAsync();
        }

        public async Task BulkAssignTasksToSprintAsync(
    BulkAssignTasksRequest request)
        {
            var sprint = await _db.Sprints
                .FirstOrDefaultAsync(x =>
                    x.Id == request.SprintId &&
                    !x.IsDeleted);


            if (sprint == null)
                throw new ValidationException("Sprint not found.");


            var tasks = await _db.EmployeeTasks
                .Where(x =>
                    request.TaskIds.Contains(x.Id) &&
                    x.SprintId == null &&
                    !x.IsDeleted)
                .ToListAsync();


            foreach (var task in tasks)
            {
                if (task.ProjectId != sprint.ProjectId)
                    continue;


                task.SprintId = sprint.Id;
            }


            await _db.SaveChangesAsync();
        }
    }
}
