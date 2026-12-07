using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using TaskFlow.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data;
using TaskFlow.DTOs.Sprint;
using TaskFlow.Exceptions;
using TaskFlow.Interfaces;
using TaskFlow.Services;
using TaskFlow.ViewModels.Sprint;

namespace TaskFlow.Controllers
{
    [Authorize(Policy = Permissions.SprintsView)]
    public class SprintController : BaseController
    {
        private readonly ISprintService _sprintService;
        private readonly IMapper _mapper;
        public SprintController(ICurrentUserServices userServices, AppDbContext context, ISprintService sprintService, IMapper mapper) : base(userServices, context)
        {
            _sprintService = sprintService;
            _mapper = mapper;
        }

        [HttpGet]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Create(int projectId)
        {
            var vm = new SprintCreateEditVM
            {
                ProjectId = projectId,
                StartDate = CurrentUser.Today,
                EndDate = CurrentUser.Today.AddDays(14)
            };

            await PopulateDropdowns(vm);

            return View(vm);
        }
        private async Task PopulateDropdowns(SprintCreateEditVM vm)
        {
            var statuses = await _sprintService.GetSprintStatusesAsync();

            vm.SprintStatuses = statuses.Select(x => new SelectListItem
            {
                Value = x.Id.ToString(),
                Text = x.Name
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Create(SprintCreateEditVM vm)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    await PopulateDropdowns(vm);
                    return View(vm);
                }

                var request = _mapper.Map<SprintRequest>(vm);

                await _sprintService.CreateAsync(request);

                TempData["success"] = "Sprint created successfully.";

                return RedirectToAction(
                    "Details",
                    "Project",
                    new { id = vm.ProjectId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);

                await PopulateDropdowns(vm);

                return View(vm);
            }
        }

        [HttpGet]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Edit(int id)
        {
            var sprint = await _sprintService.GetByIdAsync(id);

            if (sprint == null)
                return NotFound();

            var vm = new SprintCreateEditVM
            {
                Id = sprint.Id,
                ProjectId = sprint.ProjectId,
                Name = sprint.Name,
                Goal = sprint.Goal,
                Description = sprint.Description,
                SprintStatusId = sprint.SprintStatusId,
                StartDate = sprint.StartDate,
                EndDate = sprint.EndDate
            };

            await PopulateDropdowns(vm);

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Edit(int id, SprintCreateEditVM vm)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    await PopulateDropdowns(vm);
                    return View(vm);
                }

                var request = _mapper.Map<SprintRequest>(vm);

                await _sprintService.UpdateAsync(id, request);

                TempData["success"] = "Sprint updated successfully.";

                return RedirectToAction(
                    "Details",
                    "Project",
                    new { id = vm.ProjectId });
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(string.Empty, ex.Message);

                await PopulateDropdowns(vm);

                return View(vm);
            }
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var sprint = await _sprintService.GetDetailsAsync(id);

            if (sprint == null)
                return NotFound();
            ViewBag.TaskStatuses = await _db.EmployeeTaskStatus
                                        .Where(x => x.CompanyId == CompanyId && x.IsActive)
                                        .OrderBy(x => x.DisplayOrder)
                                        .ToListAsync();

            var viewModel = _mapper.Map<SprintDetailsVM>(sprint);

            // Where unfinished tasks can go when this sprint is completed.
            ViewBag.PlanningSprints = await _db.Sprints
                .Where(s => s.ProjectId == sprint.ProjectId && s.SprintStatusId == SprintStatusConstants.Planning && !s.IsDeleted && s.Id != id)
                .OrderBy(s => s.StartDate)
                .Select(s => new SelectListItem(s.Name, s.Id.ToString()))
                .ToListAsync();

            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Start(int id)
        {
            try
            {
                await _sprintService.StartAsync(id);
                TempData["success"] = "Sprint started.";
            }
            catch (ValidationException ex)
            {
                TempData["error"] = ex.Message;
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        // Retrospective notes; any time, usually after the sprint ends. Empty boxes are saved as empty.
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> SaveRetrospective(int id, string? wentWell, string? toImprove, string? actions)
        {
            var sprint = await _db.Sprints.FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
            if (sprint == null)
                return NotFound();
            string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim()[..Math.Min(text.Trim().Length, 4000)];
            (sprint.RetroWentWell, sprint.RetroToImprove, sprint.RetroActions) = (Clean(wentWell), Clean(toImprove), Clean(actions));
            await _db.SaveChangesAsync();
            TempData["success"] = "Retrospective saved.";
            return Redirect(Url.Action(nameof(Details), new { id }) + "#retrospective");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Complete(int id, int? moveToSprintId)
        {
            try
            {
                int moved = await _sprintService.CompleteAsync(id, moveToSprintId);
                TempData["success"] = moved == 0
                    ? "Sprint completed. Write down how it went on the Retrospective tab."
                    : $"Sprint completed. {moved} unfinished task(s) moved to {(moveToSprintId.HasValue ? "the selected sprint" : "the backlog")}. Write down how it went on the Retrospective tab.";
            }
            catch (ValidationException ex)
            {
                TempData["error"] = ex.Message;
            }
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Delete(int id, int projectId)
        {
            try
            {
                await _sprintService.DeleteAsync(id);

                TempData["success"] = "Sprint deleted successfully.";
            }
            catch (ValidationException ex)
            {
                TempData["error"] = ex.Message;
            }

            return RedirectToAction(
                "Details",
                "Project",
                new { id = projectId });
        }

        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> Planning(int id)
        {
            var response = await _sprintService.GetSprintPlanningAsync(id);

            var vm = _mapper.Map<SprintPlanningVM>(response);

            return View(vm);
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> AssignTasks(SprintPlanningVM model)
        {
            if (!ModelState.IsValid)
            {
                await ReloadPlanningModel(model);
                return View("Planning", model);
            }

            var request = new AssignTasksToSprintRequest
            {
                SprintId = model.SprintId,
                TaskIds = model.AvailableTasks
                    .Where(x => x.IsSelected)
                    .Select(x => x.TaskId)
                    .ToList()
            };

            if (!request.TaskIds.Any())
            {
                ModelState.AddModelError(string.Empty, "Please select at least one task.");

                await ReloadPlanningModel(model);
                return View("Planning", model);
            }

            await _sprintService.AssignTasksAsync(request);

            TempData["success"] = "Tasks assigned to sprint successfully.";

            return RedirectToAction(nameof(Details), new { id = model.SprintId });
        }
        private async Task ReloadPlanningModel(SprintPlanningVM model)
        {
            var response = await _sprintService.GetSprintPlanningAsync(model.SprintId);

            var availableTasks = _mapper.Map<List<SprintPlanningTaskVM>>(response.AvailableTasks);

            foreach (var task in availableTasks)
            {
                var selectedTask = model.AvailableTasks
                    .FirstOrDefault(x => x.TaskId == task.TaskId);

                if (selectedTask != null)
                {
                    task.IsSelected = selectedTask.IsSelected;
                }
            }

            model.SprintName = response.SprintName;
            model.ProjectId = response.ProjectId;
            model.ProjectName = response.ProjectName;
            model.AvailableTasks = availableTasks;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.SprintsManage)]
        public async Task<IActionResult> RemoveTask(int id, int sprintId)
        {
            await _sprintService.RemoveTaskFromSprintAsync(id);

            TempData["success"] = "Task removed from sprint successfully.";

            return RedirectToAction(nameof(Details), new { id = sprintId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = Permissions.TasksManage)]
        public async Task<IActionResult> UpdateTaskStatus(UpdateSprintTaskStatusRequest request)
        {
            var result = await _sprintService.UpdateTaskStatusAsync(request);

            return Json(result);
        }
    }
}
