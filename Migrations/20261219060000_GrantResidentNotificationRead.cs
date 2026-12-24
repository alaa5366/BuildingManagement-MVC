using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace BuildingManagementMvc.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261219060000_GrantResidentNotificationRead")]
public sealed class GrantResidentNotificationRead : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO dbo.RolePermissions (RoleKey, PermissionKey, Effect)
            SELECT N'resident', N'notification.self.read', 1
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.RolePermissions
                WHERE RoleKey = N'resident' AND PermissionKey = N'notification.self.read'
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Intentionally retain this additive grant. Up() is idempotent and may find
        // the row already present; deleting it here could revoke a pre-existing grant.
    }
}
