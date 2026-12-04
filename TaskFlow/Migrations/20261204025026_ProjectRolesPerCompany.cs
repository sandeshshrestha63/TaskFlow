using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class ProjectRolesPerCompany : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProjectRoles_Name",
                table: "ProjectRoles");

            migrationBuilder.AddColumn<int>(
                name: "CompanyId",
                table: "ProjectRoles",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectRoles_CompanyId_Name",
                table: "ProjectRoles",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectRoles_Companies_CompanyId",
                table: "ProjectRoles",
                column: "CompanyId",
                principalTable: "Companies",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProjectRoles_Companies_CompanyId",
                table: "ProjectRoles");

            migrationBuilder.DropIndex(
                name: "IX_ProjectRoles_CompanyId_Name",
                table: "ProjectRoles");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "ProjectRoles");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectRoles_Name",
                table: "ProjectRoles",
                column: "Name",
                unique: true);
        }
    }
}
