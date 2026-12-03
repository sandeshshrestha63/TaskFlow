using TaskFlow.DTOs.Sprint;

namespace TaskFlow.Interfaces
{
    public interface ISprintService
    {
        Task<SprintResponse?> GetByIdAsync(int sprintId);
        Task<SprintResponse> CreateAsync(SprintRequest request);
        Task<List<SprintListResponse>> GetByProjectAsync(int projectId);
        Task UpdateAsync(int sprintId, SprintRequest request);
        Task DeleteAsync(int sprintId);
        Task<SprintDetailsResponse?> GetDetailsAsync(int sprintId);
        Task<List<SprintStatusResponse>> GetSprintStatusesAsync();

        // Sprint Planning
        Task<SprintPlanningResponse> GetSprintPlanningAsync(int sprintId);
        Task AssignTasksAsync(AssignTasksToSprintRequest request);
        Task RemoveTaskFromSprintAsync(int taskId);
        Task<UpdateTaskStatusResponse> UpdateTaskStatusAsync(UpdateSprintTaskStatusRequest request);
        Task StartAsync(int sprintId);
        Task<int> CompleteAsync(int sprintId, int? moveToSprintId);
    }
}
