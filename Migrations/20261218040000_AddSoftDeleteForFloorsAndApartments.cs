using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace BuildingManagementMvc.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218040000_AddSoftDeleteForFloorsAndApartments")]
public sealed class AddSoftDeleteForFloorsAndApartments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF COL_LENGTH(N'dbo.Floors', N'IsDeleted') IS NULL
                ALTER TABLE dbo.Floors ADD IsDeleted bit NOT NULL CONSTRAINT DF_Floors_IsDeleted DEFAULT (0);
            IF COL_LENGTH(N'dbo.Floors', N'DeletedAtUtc') IS NULL
                ALTER TABLE dbo.Floors ADD DeletedAtUtc datetime2(0) NULL;
            IF COL_LENGTH(N'dbo.Floors', N'DeletedBy') IS NULL
                ALTER TABLE dbo.Floors ADD DeletedBy nvarchar(200) NOT NULL CONSTRAINT DF_Floors_DeletedBy DEFAULT (N'');

            IF COL_LENGTH(N'dbo.Apartments', N'IsDeleted') IS NULL
                ALTER TABLE dbo.Apartments ADD IsDeleted bit NOT NULL CONSTRAINT DF_Apartments_IsDeleted DEFAULT (0);
            IF COL_LENGTH(N'dbo.Apartments', N'DeletedAtUtc') IS NULL
                ALTER TABLE dbo.Apartments ADD DeletedAtUtc datetime2(0) NULL;
            IF COL_LENGTH(N'dbo.Apartments', N'DeletedBy') IS NULL
                ALTER TABLE dbo.Apartments ADD DeletedBy nvarchar(200) NOT NULL CONSTRAINT DF_Apartments_DeletedBy DEFAULT (N'');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE dbo.Apartments DROP COLUMN IF EXISTS DeletedBy;
            ALTER TABLE dbo.Apartments DROP COLUMN IF EXISTS DeletedAtUtc;
            ALTER TABLE dbo.Apartments DROP COLUMN IF EXISTS IsDeleted;
            ALTER TABLE dbo.Floors DROP COLUMN IF EXISTS DeletedBy;
            ALTER TABLE dbo.Floors DROP COLUMN IF EXISTS DeletedAtUtc;
            ALTER TABLE dbo.Floors DROP COLUMN IF EXISTS IsDeleted;
            """);
    }
}
