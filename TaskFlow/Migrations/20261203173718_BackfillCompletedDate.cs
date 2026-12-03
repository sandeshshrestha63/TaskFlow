using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class BackfillCompletedDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tasks completed from the sprint page never got a CompletedDate; best guess is their last update.
            migrationBuilder.Sql(@"UPDATE t SET t.CompletedDate = COALESCE(t.UpdatedDate, t.CreatedDate)
                FROM EmployeeTasks t JOIN EmployeeTaskStatus s ON s.Id = t.EmployeeTaskStatusId
                WHERE s.Name = 'Completed' AND t.CompletedDate IS NULL;");
            // Reopened tasks kept an old CompletedDate.
            migrationBuilder.Sql(@"UPDATE t SET t.CompletedDate = NULL
                FROM EmployeeTasks t JOIN EmployeeTaskStatus s ON s.Id = t.EmployeeTaskStatusId
                WHERE s.Name <> 'Completed' AND t.CompletedDate IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
