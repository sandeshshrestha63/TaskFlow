namespace TaskFlow.DTOs.Sprint
{
    // One project member's capacity for the rest of a sprint vs. the open work assigned to them (hours).
    public record MemberCapacity(string Name, decimal CapacityHours, decimal AssignedHours, int LeaveDays = 0);
}
