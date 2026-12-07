using TaskFlow.ViewModels.Dashboard;

namespace TaskFlow.Interfaces
{
    public interface IDashboardService
    {
        Task<EmployeeDashboardVM> GetEmployeeDashboardAsync(int companyId, int employeeId);
        Task<CompanyDashboardVM> GetCompanyDashboardAsync(int companyId);
        Task<SuperAdminDashboardVM> GetSuperAdminDashboardAsync();
        Task<ReportsVM> GetReportsAsync(int weeks, int? projectId, TimeZoneInfo zone, DateTime today);

    }
}
