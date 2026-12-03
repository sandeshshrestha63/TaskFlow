using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyWeekendDays : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WeekendDays",
                table: "Companies",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "Saturday,Sunday"); // existing companies keep the previous rule
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WeekendDays",
                table: "Companies");
        }
    }
}
