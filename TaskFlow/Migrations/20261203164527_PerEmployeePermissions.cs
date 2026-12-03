using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Migrations
{
    /// <inheritdoc />
    public partial class PerEmployeePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RolePermissions_CompanyId_Role_Permission",
                table: "RolePermissions");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "RolePermissions",
                type: "nvarchar(450)",
                nullable: true);

            // Each existing Employee keeps what the company-wide Employee list gave them, as their own list.
            migrationBuilder.Sql(@"INSERT INTO RolePermissions (CompanyId, Role, UserId, Permission)
                SELECT d.CompanyId, 'Employee', u.Id, d.Permission
                FROM RolePermissions d
                JOIN AspNetUsers u ON u.CompanyId = d.CompanyId
                JOIN AspNetUserRoles ur ON ur.UserId = u.Id
                JOIN AspNetRoles r ON r.Id = ur.RoleId AND r.Name = 'Employee'
                WHERE d.Role = 'Employee' AND d.UserId IS NULL;");
            migrationBuilder.Sql("DELETE FROM RolePermissions WHERE Role = 'Employee' AND UserId IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_CompanyId_Role_UserId_Permission",
                table: "RolePermissions",
                columns: new[] { "CompanyId", "Role", "UserId", "Permission" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_UserId",
                table: "RolePermissions",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_RolePermissions_AspNetUsers_UserId",
                table: "RolePermissions",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RolePermissions_AspNetUsers_UserId",
                table: "RolePermissions");

            migrationBuilder.DropIndex(
                name: "IX_RolePermissions_CompanyId_Role_UserId_Permission",
                table: "RolePermissions");

            migrationBuilder.DropIndex(
                name: "IX_RolePermissions_UserId",
                table: "RolePermissions");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "RolePermissions");

            migrationBuilder.CreateIndex(
                name: "IX_RolePermissions_CompanyId_Role_Permission",
                table: "RolePermissions",
                columns: new[] { "CompanyId", "Role", "Permission" },
                unique: true);
        }
    }
}
