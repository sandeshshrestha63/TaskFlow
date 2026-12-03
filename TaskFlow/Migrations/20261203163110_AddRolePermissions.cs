using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class AddRolePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RolePermissions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Permission = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RolePermissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RolePermissions_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_CompanyId_Role_Permission",
                table: "RolePermissions",
                columns: new[] { "CompanyId", "Role", "Permission" },
                unique: true);

            // Existing companies: every feature enabled, Employees get Permissions.EmployeeDefaults.
            migrationBuilder.Sql(@"INSERT INTO RolePermissions (CompanyId, Role, Permission)
                SELECT c.Id, 'CompanyAdmin', p.Permission FROM Companies c
                CROSS JOIN (VALUES ('Projects.View'), ('Projects.Manage'), ('Members.Manage'), ('Sprints.View'),
                                   ('Sprints.Manage'), ('Tasks.View'), ('Tasks.Manage'), ('Settings.Manage')) p(Permission);");
            migrationBuilder.Sql(@"INSERT INTO RolePermissions (CompanyId, Role, Permission)
                SELECT c.Id, 'Employee', p.Permission FROM Companies c
                CROSS JOIN (VALUES ('Projects.View'), ('Sprints.View'), ('Tasks.View'), ('Tasks.Manage')) p(Permission);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RolePermissions");
        }
    }
}
