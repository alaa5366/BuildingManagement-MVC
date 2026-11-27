using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace BuildingManagementMvc.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261127150000_AddMobileApiSessionStorage")]
public sealed class AddMobileApiSessionStorage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'dbo.MobileRefreshSessions', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.MobileRefreshSessions
                (
                    SessionId uniqueidentifier NOT NULL CONSTRAINT PK_MobileRefreshSessions PRIMARY KEY,
                    AccountId nvarchar(64) NOT NULL,
                    DeviceId nvarchar(200) NOT NULL,
                    TokenHash varbinary(32) NOT NULL,
                    CreatedAtUtc datetime2(0) NOT NULL,
                    ExpiresAtUtc datetime2(0) NOT NULL,
                    RevokedAtUtc datetime2(0) NULL,
                    BuildingId nvarchar(64) NULL,
                    ApartmentId nvarchar(64) NULL,
                    Role nvarchar(40) NOT NULL,
                    SecurityStamp nvarchar(128) NOT NULL,
                    Email nvarchar(256) NOT NULL,
                    DisplayName nvarchar(200) NOT NULL,
                    TenantId uniqueidentifier NULL,
                    PermissionsJson nvarchar(max) NOT NULL,
                    MfaVerifiedAtUtc datetime2(0) NULL
                );
            END;

            IF COL_LENGTH(N'dbo.MobileRefreshSessions', N'MfaVerifiedAtUtc') IS NULL
                ALTER TABLE dbo.MobileRefreshSessions ADD MfaVerifiedAtUtc datetime2(0) NULL;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileRefreshSessions') AND name = N'UX_MobileRefreshSessions_TokenHash')
                CREATE UNIQUE INDEX UX_MobileRefreshSessions_TokenHash ON dbo.MobileRefreshSessions(TokenHash);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileRefreshSessions') AND name = N'IX_MobileRefreshSessions_Account_Active')
                CREATE INDEX IX_MobileRefreshSessions_Account_Active ON dbo.MobileRefreshSessions(AccountId, RevokedAtUtc, ExpiresAtUtc);

            IF OBJECT_ID(N'dbo.MobileMfaChallenges', N'U') IS NULL
            BEGIN
                CREATE TABLE dbo.MobileMfaChallenges
                (
                    ChallengeId uniqueidentifier NOT NULL CONSTRAINT PK_MobileMfaChallenges PRIMARY KEY,
                    TokenHash varbinary(32) NOT NULL,
                    AccountId nvarchar(64) NOT NULL,
                    DeviceId nvarchar(200) NOT NULL,
                    Role nvarchar(40) NOT NULL,
                    SecurityStamp nvarchar(128) NOT NULL,
                    Email nvarchar(256) NOT NULL,
                    DisplayName nvarchar(200) NOT NULL,
                    BuildingId nvarchar(64) NOT NULL,
                    ApartmentId nvarchar(64) NULL,
                    TenantId uniqueidentifier NULL,
                    PermissionsJson nvarchar(max) NOT NULL,
                    CreatedAtUtc datetime2(0) NOT NULL,
                    ExpiresAtUtc datetime2(0) NOT NULL,
                    Attempts tinyint NOT NULL CONSTRAINT DF_MobileMfaChallenges_Attempts DEFAULT (0),
                    ConsumedAtUtc datetime2(0) NULL
                );
            END;

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileMfaChallenges') AND name = N'UX_MobileMfaChallenges_TokenHash')
                CREATE UNIQUE INDEX UX_MobileMfaChallenges_TokenHash ON dbo.MobileMfaChallenges(TokenHash);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MobileMfaChallenges') AND name = N'IX_MobileMfaChallenges_Account_Active')
                CREATE INDEX IX_MobileMfaChallenges_Account_Active ON dbo.MobileMfaChallenges(AccountId, ConsumedAtUtc, ExpiresAtUtc);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS dbo.MobileMfaChallenges;
            DROP TABLE IF EXISTS dbo.MobileRefreshSessions;
            """);
    }
}
