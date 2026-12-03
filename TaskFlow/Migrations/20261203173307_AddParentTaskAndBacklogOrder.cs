using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class AddParentTaskAndBacklogOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "BacklogOrder",
                table: "EmployeeTasks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ParentTaskId",
                table: "EmployeeTasks",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeTasks_ParentTaskId",
                table: "EmployeeTasks",
                column: "ParentTaskId");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeTasks_EmployeeTasks_ParentTaskId",
                table: "EmployeeTasks",
                column: "ParentTaskId",
                principalTable: "EmployeeTasks",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeTasks_EmployeeTasks_ParentTaskId",
                table: "EmployeeTasks");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeTasks_ParentTaskId",
                table: "EmployeeTasks");

            migrationBuilder.DropColumn(
                name: "BacklogOrder",
                table: "EmployeeTasks");

            migrationBuilder.DropColumn(
                name: "ParentTaskId",
                table: "EmployeeTasks");
        }
    }
}
