using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyIdToChildTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "TaskComments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "TaskActivities",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "Sprints",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ProjectMembers",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "EmployeeTaskAttachments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Backfill existing rows from their parent before the foreign keys are added.
            migrationBuilder.Sql("UPDATE s SET s.CompanyId = p.CompanyId FROM Sprints s JOIN Projects p ON p.Id = s.ProjectId;");
            migrationBuilder.Sql("UPDATE m SET m.CompanyId = p.CompanyId FROM ProjectMembers m JOIN Projects p ON p.Id = m.ProjectId;");
            migrationBuilder.Sql("UPDATE c SET c.CompanyId = t.CompanyId FROM TaskComments c JOIN EmployeeTasks t ON t.Id = c.EmployeeTaskId;");
            migrationBuilder.Sql("UPDATE a SET a.CompanyId = t.CompanyId FROM TaskActivities a JOIN EmployeeTasks t ON t.Id = a.EmployeeTaskId;");
            migrationBuilder.Sql("UPDATE a SET a.CompanyId = t.CompanyId FROM EmployeeTaskAttachments a JOIN EmployeeTasks t ON t.Id = a.EmployeeTaskId;");

            migrationBuilder.CreateIndex(
                name: "IX_TaskComments_CompanyId",
                table: "TaskComments",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_TaskActivities_CompanyId",
                table: "TaskActivities",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Sprints_CompanyId",
                table: "Sprints",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMembers_CompanyId",
                table: "ProjectMembers",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeTaskAttachments_CompanyId",
                table: "EmployeeTaskAttachments",
                column: "CompanyId");

            migrationBuilder.AddForeignKey(
                name: "FK_EmployeeTaskAttachments_Companies_CompanyId",
                table: "EmployeeTaskAttachments",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectMembers_Companies_CompanyId",
                table: "ProjectMembers",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Sprints_Companies_CompanyId",
                table: "Sprints",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskActivities_Companies_CompanyId",
                table: "TaskActivities",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TaskComments_Companies_CompanyId",
                table: "TaskComments",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EmployeeTaskAttachments_Companies_CompanyId",
                table: "EmployeeTaskAttachments");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectMembers_Companies_CompanyId",
                table: "ProjectMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_Sprints_Companies_CompanyId",
                table: "Sprints");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskActivities_Companies_CompanyId",
                table: "TaskActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_TaskComments_Companies_CompanyId",
                table: "TaskComments");

            migrationBuilder.DropIndex(
                name: "IX_TaskComments_CompanyId",
                table: "TaskComments");

            migrationBuilder.DropIndex(
                name: "IX_TaskActivities_CompanyId",
                table: "TaskActivities");

            migrationBuilder.DropIndex(
                name: "IX_Sprints_CompanyId",
                table: "Sprints");

            migrationBuilder.DropIndex(
                name: "IX_ProjectMembers_CompanyId",
                table: "ProjectMembers");

            migrationBuilder.DropIndex(
                name: "IX_EmployeeTaskAttachments_CompanyId",
                table: "EmployeeTaskAttachments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "TaskComments");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "TaskActivities");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Sprints");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ProjectMembers");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "EmployeeTaskAttachments");
        }
    }
}
