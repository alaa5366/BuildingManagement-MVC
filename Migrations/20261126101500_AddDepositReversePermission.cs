using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace BuildingManagementMvc.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261126101500_AddDepositReversePermission")]
public sealed class AddDepositReversePermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            INSERT INTO dbo.RolePermissions (RoleKey, PermissionKey, Effect)
            SELECT legacy.RoleKey, N'deposit.reverse', legacy.Effect
            FROM dbo.RolePermissions AS legacy
            WHERE legacy.PermissionKey = N'wallet.manage'
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.RolePermissions AS currentGrant
                  WHERE currentGrant.RoleKey = legacy.RoleKey
                    AND currentGrant.PermissionKey = N'deposit.reverse'
              );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM dbo.RolePermissions WHERE PermissionKey = N'deposit.reverse';");
    }
}