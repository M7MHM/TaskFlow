using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.Infrastructure.Persistence.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddTenantIdCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Tasks_TenantId_NotEmpty",
                table: "Tasks",
                sql: "\"TenantId\" <> '00000000-0000-0000-0000-000000000000'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Projects_TenantId_NotEmpty",
                table: "Projects",
                sql: "\"TenantId\" <> '00000000-0000-0000-0000-000000000000'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Tasks_TenantId_NotEmpty",
                table: "Tasks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Projects_TenantId_NotEmpty",
                table: "Projects");
        }
    }
}
