using Microsoft.AspNetCore.SignalR;
using TaskFlow.Interfaces;

namespace TaskFlow.Services
{
    // Live updates over SignalR. Each connection joins its company group and its own employee group;
    // the server pushes "notification" (bell count) and "taskStatus" (board moves). Login is required
    // (global fallback policy), and groups come from the user's own claims, never from the client.
    public class LiveHub : Hub
    {
        private readonly ICurrentUserServices _currentUser;

        public LiveHub(ICurrentUserServices currentUser)
        {
            _currentUser = currentUser;
        }

        public static string CompanyGroup(int companyId) => $"company-{companyId}";
        public static string EmployeeGroup(int employeeId) => $"employee-{employeeId}";

        public override async Task OnConnectedAsync()
        {
            if (_currentUser.CompanyId > 0)
                await Groups.AddToGroupAsync(Context.ConnectionId, CompanyGroup(_currentUser.CompanyId));
            if (_currentUser.EmployeeId > 0)
                await Groups.AddToGroupAsync(Context.ConnectionId, EmployeeGroup(_currentUser.EmployeeId));
            await base.OnConnectedAsync();
        }
    }
}
