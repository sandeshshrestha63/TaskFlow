using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class AddRetrospectiveAndBoardLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RetroActions",
                table: "Sprints",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetroToImprove",
                table: "Sprints",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RetroWentWell",
                table: "Sprints",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WipLimit",
                table: "EmployeeTaskStatus",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RetroActions",
                table: "Sprints");

            migrationBuilder.DropColumn(
                name: "RetroToImprove",
                table: "Sprints");

            migrationBuilder.DropColumn(
                name: "RetroWentWell",
                table: "Sprints");

            migrationBuilder.DropColumn(
                name: "WipLimit",
                table: "EmployeeTaskStatus");
        }
    }
}
