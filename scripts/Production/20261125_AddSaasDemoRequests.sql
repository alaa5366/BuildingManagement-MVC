/*
  Production deployment: AddSaasDemoRequests
  Generated from EF Core migration 20261125034603_AddSaasDemoRequests.
  Review the server/database shown below before execution.
  This script adds one new table and its indexes; it does not alter existing business data.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

SELECT @@SERVERNAME AS ServerName, DB_NAME() AS DatabaseName;

-- User-confirmed production database name. Verify the SQL Server instance before execution.
DECLARE @ExpectedProductionDatabase sysname = N'db79183';

IF @ExpectedProductionDatabase IS NULL
   OR LTRIM(RTRIM(@ExpectedProductionDatabase)) = N''
   OR LEFT(@ExpectedProductionDatabase, 2) = N'__'
    THROW 51006, 'Set @ExpectedProductionDatabase to the verified production database name before execution.', 1;

IF DB_NAME() <> @ExpectedProductionDatabase
    THROW 51007, 'The connected database does not match @ExpectedProductionDatabase. No changes were made.', 1;

IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
    THROW 51000, 'Refusing to run against a SQL Server system database.', 1;

IF DB_NAME() = N'BuildingManagement_RestoreTest'
    THROW 51001, 'Refusing to run production deployment SQL against the RestoreTest database.', 1;

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    THROW 51002, 'EF migrations history table dbo.__EFMigrationsHistory was not found.', 1;

IF NOT EXISTS (
    SELECT 1 FROM dbo.__EFMigrationsHistory
    WHERE MigrationId = N'20261125002010_SaasQuarterlySemiAnnualBilling'
)
    THROW 51003, 'The expected predecessor migration is missing. Stop and review the database migration history.', 1;

IF NOT EXISTS (
    SELECT 1 FROM dbo.__EFMigrationsHistory
    WHERE MigrationId = N'20261125034603_AddSaasDemoRequests'
) AND OBJECT_ID(N'dbo.DemoRequests', N'U') IS NOT NULL
    THROW 51004, 'dbo.DemoRequests already exists but its migration is not recorded. Stop and reconcile schema history.', 1;

IF EXISTS (
    SELECT 1 FROM dbo.__EFMigrationsHistory
    WHERE MigrationId = N'20261125034603_AddSaasDemoRequests'
) AND OBJECT_ID(N'dbo.DemoRequests', N'U') IS NULL
    THROW 51005, 'Migration history says DemoRequests is applied, but the table is missing.', 1;

BEGIN TRY
    BEGIN TRANSACTION;
    IF NOT EXISTS (
        SELECT * FROM [dbo].[__EFMigrationsHistory]
        WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
    )
    BEGIN
        CREATE TABLE [dbo].[DemoRequests] (
            [DemoRequestId] uniqueidentifier NOT NULL,
            [Name] nvarchar(120) NOT NULL,
            [Organization] nvarchar(160) NOT NULL,
            [Email] nvarchar(254) NOT NULL,
            [Phone] nvarchar(32) NULL,
            [BuildingCountRange] nvarchar(32) NULL,
            [Message] nvarchar(1000) NULL,
            [Status] tinyint NOT NULL,
            [SubmittedAtUtc] datetime2(3) NOT NULL,
            [PrivacyConsentAtUtc] datetime2(3) NOT NULL,
            [UpdatedAtUtc] datetime2(3) NULL,
            [RowVersion] rowversion NOT NULL,
            CONSTRAINT [PK_DemoRequests] PRIMARY KEY ([DemoRequestId]),
            CONSTRAINT [CK_DemoRequests_RequiredText] CHECK (LEN(LTRIM(RTRIM([Name]))) > 0 AND LEN(LTRIM(RTRIM([Organization]))) > 0 AND LEN(LTRIM(RTRIM([Email]))) > 0 AND [Status] IN (0,1,2,3,4))
        );
    END;

    IF NOT EXISTS (
        SELECT * FROM [dbo].[__EFMigrationsHistory]
        WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
    )
    BEGIN
        CREATE INDEX [IX_DemoRequests_Email] ON [dbo].[DemoRequests] ([Email]);
    END;

    IF NOT EXISTS (
        SELECT * FROM [dbo].[__EFMigrationsHistory]
        WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
    )
    BEGIN
        CREATE INDEX [IX_DemoRequests_Status_Submitted] ON [dbo].[DemoRequests] ([Status], [SubmittedAtUtc]);
    END;

    IF NOT EXISTS (
        SELECT * FROM [dbo].[__EFMigrationsHistory]
        WHERE [MigrationId] = N'20261125034603_AddSaasDemoRequests'
    )
    BEGIN
        INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
        VALUES (N'20261125034603_AddSaasDemoRequests', N'8.0.10');
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
