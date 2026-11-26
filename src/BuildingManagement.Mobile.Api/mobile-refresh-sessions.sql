/*
  Additive mobile authentication storage in the existing BuildingManagement application database.
  Run against a QA database first, after backup, before enabling mobile login/refresh/MFA.
  Do not run against production until QA validation and an approved deployment.
*/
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
        PermissionsJson nvarchar(max) NOT NULL
    );
    CREATE UNIQUE INDEX UX_MobileRefreshSessions_TokenHash ON dbo.MobileRefreshSessions(TokenHash);
    CREATE INDEX IX_MobileRefreshSessions_Account_Active ON dbo.MobileRefreshSessions(AccountId, RevokedAtUtc, ExpiresAtUtc);
END;

IF OBJECT_ID(N'dbo.MobileRefreshSessions', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.MobileRefreshSessions', N'MfaVerifiedAtUtc') IS NULL
    ALTER TABLE dbo.MobileRefreshSessions ADD MfaVerifiedAtUtc datetime2(0) NULL;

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
    CREATE UNIQUE INDEX UX_MobileMfaChallenges_TokenHash ON dbo.MobileMfaChallenges(TokenHash);
    CREATE INDEX IX_MobileMfaChallenges_Account_Active ON dbo.MobileMfaChallenges(AccountId, ConsumedAtUtc, ExpiresAtUtc);
END;
