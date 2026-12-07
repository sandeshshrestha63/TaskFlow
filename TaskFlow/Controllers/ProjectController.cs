using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.Web.CodeGenerators.Mvc.Templates.Blazor;
using TaskFlow.Constants;
using TaskFlow.Data;
using TaskFlow.DTOs.Project;
using TaskFlow.DTOs.ProjectMember;
using TaskFlow.DTOs.Sprint;
using TaskFlow.Exceptions;
using TaskFlow.Extensions;
using TaskFlow.Interfaces;
using TaskFlow.ViewModels.Project;
using TaskFlow.ViewModels.Sprint;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Permissions.ProjectsView)]
    public class ProjectController : BaseController
    {
        private readonly ISprintService _sprintService;
        private readonly IProjectService _projectService;
        private readonly IProjectMemberService _projectMemberService;
        private readonly IMapper _mapper;
        public ProjectController(ICurrentUserServices userServices, AppDbContext context, IProjectService projectService,IProjectMemberService projectMemberService, IMapper mapper, ISprintService sprintService) : base(userServices, context)
        {
            _projectService = projectService;
            _projectMemberService = projectMemberService;
            _mapper = mapper;
            _sprintService = sprintService;
        }

        #region Project
        [HttpGet]
        public async Task<IActionResult> Index(ProjectIndexVM vm)
        {
            await LoadProjectDropdowns(vm);

            var request = _mapper.Map<ProjectListRequest>(vm);

            request.CompanyId = CompanyId;

            var projects = await _projectService.GetProjectsAsync(request);

            // shortcut: pages the company's loaded project list in memory; fine for hundreds of projects,
            // move Skip/Take into GetProjectsAsync if a company ever has thousands.
            const int pageSize = 25;
            vm.TotalPages = Math.Max(1, (int)Math.Ceiling(projects.Count / (double)pageSize));
            vm.Page = Math.Clamp(vm.Page, 1, vm.TotalPages);
            vm.Projects = _mapper.Map<List<ProjectListItemVM>>(projects.Skip((vm.Page - 1) * pageSize).Take(pageSize));

            return View(vm);
        }
        
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Create()
        {
            var vm = new ProjectCreateVM
            {
                StartDate = CurrentUser.Today
            };

            await LoadDropdowns(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Create(ProjectCreateVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadDropdowns(vm);
                return View(vm);
            }

            // Names are unique within a company (the company filter scopes this query).
            if (await _db.Projects.AnyAsync(x => x.Name == vm.Name && x.Id != vm.Id && !x.IsDeleted))
            {
                ModelState.AddModelError(nameof(vm.Name), "A project with this name already exists.");
                await LoadDropdowns(vm);
                return View(vm);
            }

            if (await PlanRefusalAsync(CompanyId, person: false) is string full)
            {
                ModelState.AddModelError("", full);
                await LoadDropdowns(vm);
                return View(vm);
            }

            var request = _mapper.Map<ProjectCreateRequest>(vm);

            request.CompanyId = CompanyId;
            request.CreatedByEmployeeId = EmployeeId;

            var projectId = await _projectService.CreateProjectAsync(request);

            SuccessMessage("Project created successfully.");

            return RedirectToAction(nameof(Details), new { id = projectId });
        }

        public async Task<IActionResult> Details(int id)
        {
            var response = await _projectService.GetProjectDetailsAsync(id);
            var vm = _mapper.Map<ProjectDetailsVM>(response);
            var sprintResponses = await _sprintService.GetByProjectAsync(id);

            var backlog = await _projectService.GetProjectBacklogAsync(id);

            vm.Backlog = _mapper.Map<ProjectBacklogVM>(backlog);

            vm.Sprints = _mapper.Map<List<SprintListVM>>(sprintResponses);

            return View(vm);
        }

        [HttpGet]
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Edit(int id)
        {
            var companyId = CompanyId;

            var project = await _projectService.GetProjectByIdAsync(id, companyId);

            var vm = _mapper.Map<ProjectCreateVM>(project);

            await LoadDropdowns(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Edit(ProjectCreateVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadDropdowns(vm);
                return View(vm);
            }

            // Names are unique within a company (the company filter scopes this query).
            if (await _db.Projects.AnyAsync(x => x.Name == vm.Name && x.Id != vm.Id && !x.IsDeleted))
            {
                ModelState.AddModelError(nameof(vm.Name), "A project with this name already exists.");
                await LoadDropdowns(vm);
                return View(vm);
            }

            var request = _mapper.Map<ProjectCreateRequest>(vm);

            request.CompanyId = CompanyId;

            await _projectService.UpdateProjectAsync(request);

            TempData["Success"] = "Project updated successfully.";

            return RedirectToAction(nameof(Details), new { id = vm.Id });
        }

        [HttpGet]
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Archive(int id)
        {
            var companyId = CompanyId;

            var project = await _projectService.GetProjectByIdAsync(id, companyId);

            var vm = _mapper.Map<ProjectCreateVM>(project);

            await LoadDropdowns(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.ProjectsManage)]
        public async Task<IActionResult> Archive(ProjectCreateVM vm)
        {
            await _projectService.DeleteProjectAsync(vm.Id, CompanyId);

            TempData["Success"] = "Project archived successfully.";

            return RedirectToAction(nameof(Index));
        }
        #endregion

        #region Project Members

        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> AddMember(int projectId)
        {
            var vm = new ProjectMemberFormVM
            {
                ProjectId = projectId,
                DailyCapacityHours = 8,
                AllocationPercent = 100
            };

            await LoadMemberDropdowns(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> AddMember(ProjectMemberFormVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadMemberDropdowns(vm);
                return View(vm);
            }

            try
            {
                var request = _mapper.Map<ProjectMemberRequest>(vm);

                await _projectMemberService.AddMemberAsync(request);

                TempData["Success"] = "Project member added successfully.";

                return RedirectToAction(nameof(Details), new { id = vm.ProjectId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);

                await LoadMemberDropdowns(vm);

                return View(vm);
            }
        }

        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> EditMember(int id)
        {
            try
            {
                var vm = await _projectMemberService.GetProjectMemberForEditAsync(id);

                await LoadMemberDropdowns(vm);

                return View(vm);
            }
            catch (ValidationException ex)
            {
                TempData["Error"] = ex.Message;

                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> EditMember(ProjectMemberFormVM vm)
        {
            if (!ModelState.IsValid)
            {
                await LoadMemberDropdowns(vm);
                return View(vm);
            }

            try
            {
                var request = _mapper.Map<ProjectMemberRequest>(vm);

                await _projectMemberService.UpdateProjectMemberAsync(request);

                TempData["Success"] = "Project member updated successfully.";

                return RedirectToAction(nameof(Details), new { id = vm.ProjectId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);

                await LoadMemberDropdowns(vm);

                return View(vm);
            }
        }

        [HttpGet]
        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> DeleteMember(int id)
        {
            var member = await _projectMemberService.GetProjectMemberAsync(id);

            return View(member);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.MembersManage)]
        public async Task<IActionResult> DeleteMember(ProjectMemberSummaryResponse model)
        {
            try
            {
                await _projectMemberService.RemoveProjectMemberAsync(model.ProjectMemberId);

                TempData["Success"] = "Project member removed successfully.";

                return RedirectToAction(nameof(Details), new { id = model.ProjectId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);

                return View(model);
            }
        }

        #endregion

        #region Project Backlog

        [HttpGet]
        public async Task<IActionResult> Backlog(int id)
        {
            var response = await _projectService.GetProjectBacklogAsync(id);

            var model = _mapper.Map<ProjectBacklogVM>(response);

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> MoveBacklogTask(int id, bool up)
        {
            try
            {
                int projectId = await _projectService.MoveBacklogTaskAsync(id, up);
                return Redirect(Url.Action(nameof(Details), new { id = projectId }) + "#backlogs");
            }
            catch (ValidationException ex)
            {
                ErrorMessage(ex.Message);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> AssignTaskToSprint(AssignBacklogTaskRequest request)
        {
            await _projectService.AssignTaskToSprintAsync(request);

            TempData["success"] =
                "Task added to sprint successfully.";

            return RedirectToAction(
                nameof(Details),
                new { id = await _projectService.GetProjectIdByTaskAsync(request.TaskId) });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> BulkAssignTasks(BulkAssignTasksVM model)
        {
            var selectedTaskIds = model.Tasks.Where(x => x.IsSelected).Select(x => x.Id).ToList();

            if (!selectedTaskIds.Any())
            {
                TempData["error"] = "Please select at least one task.";

                return RedirectToAction(nameof(Details), new { id = model.ProjectId });
            }

            var request = new BulkAssignTasksRequest
            {
                ProjectId = model.ProjectId,

                SprintId = model.SprintId,

                TaskIds = selectedTaskIds
            };

            await _projectService.BulkAssignTasksToSprintAsync(request);

            TempData["success"] = "Selected tasks added to sprint successfully.";

            return RedirectToAction(nameof(Details), new { id = model.ProjectId });
        }

        #endregion

        #region Dropdowns
        private async Task LoadProjectDropdowns(ProjectIndexVM vm)
        {
            vm.Statuses = await _db.ProjectStatus.Where(x => x.IsActive).OrderBy(x => x.DisplayOrder)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.Name
                })
                .ToListAsync();

            vm.Priorities = await _db.ProjectPriorities.Where(x => x.IsActive).OrderBy(x => x.DisplayOrder)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.Name
                })
                .ToListAsync();

            vm.Statuses.Insert(0, new SelectListItem
            {
                Value = "",
                Text = "All Statuses"
            });

            vm.Priorities.Insert(0, new SelectListItem
            {
                Value = "",
                Text = "All Priorities"
            });
        }
        private async Task LoadDropdowns(ProjectCreateVM vm)
        {
            var priorities = await _db.ProjectPriorities.Where(x => x.IsActive).OrderBy(x => x.DisplayOrder).Select(a => new SelectListItem
            {
                Text = a.Name,
                Value = a.Id.ToString()
            }).ToListAsync();
            vm.ProjectPriorities.AddRange(priorities);
        }

        private async Task LoadMemberDropdowns(ProjectMemberFormVM vm)
        {
            // Get the project company
            var project = await _db.Projects
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == vm.ProjectId &&
                    !x.IsDeleted);

            if (project is null)
            {
                throw new ValidationException("The selected project could not be found.");
            }

            // Only load employees when adding a new member.
            // Employee cannot be changed once assigned to a project.
            if (vm.ProjectMemberId == 0)
            {
                // Get employee IDs already assigned to this project
                var assignedEmployeeIds = await _db.ProjectMembers
                    .AsNoTracking()
                    .Where(x =>
                        x.ProjectId == vm.ProjectId &&
                        x.IsActive)
                    .Select(x => x.EmployeeId)
                    .ToListAsync();

                vm.Employees = await _db.Employees
                    .AsNoTracking()
                    .Where(x =>
                        x.CompanyId == project.CompanyId &&
                        !assignedEmployeeIds.Contains(x.Id))
                    .OrderBy(x => x.FirstName)
                    .ThenBy(x => x.LastName)
                    .Select(x => new SelectListItem
                    {
                        Value = x.Id.ToString(),
                        Text = x.GetFullName()
                    })
                    .ToListAsync();
            }

            // Project Roles
            vm.ProjectRoles = await _db.ProjectRoles
                .AsNoTracking()
                .Where(x => x.IsActive)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.Name
                })
                .ToListAsync();
        }
        #endregion
    }
}
