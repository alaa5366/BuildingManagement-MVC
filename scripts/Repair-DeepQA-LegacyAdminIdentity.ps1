[CmdletBinding()]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$targetDatabase = 'BuildingManagement_DeepQA_20261120'
$backupPath = 'C:\Users\alaa5\BuildingManagement_DeepQA_20261120_pre_identity_repair.bak'
$connectionString = "Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=$targetDatabase;Integrated Security=True;MultipleActiveResultSets=True;TrustServerCertificate=True"
$actorId = '4c153a46-2ad4-4c69-8688-b1b633886fe6'
$sourceKey = '212665b071bb47d9ba92cc587995a496'
$pairedSourceKey = '73c76f2c7fe942d3bacfc712f6e9c1eb'
if (-not (Test-Path -LiteralPath $backupPath)) { throw "Verified pre-repair backup is missing: $backupPath" }
$master = [System.Data.SqlClient.SqlConnection]::new('Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=master;Integrated Security=True;TrustServerCertificate=True')
$master.Open()
try {
    $cmd = $master.CreateCommand()
    $cmd.CommandTimeout = 0
    $cmd.CommandText = "SELECT DB_ID(N'$targetDatabase')"
    if ($null -eq ($dbId = $cmd.ExecuteScalar()) -or $dbId -is [DBNull]) { throw "Target database $targetDatabase does not exist." }
    $cmd = $master.CreateCommand()
    $cmd.CommandTimeout = 0
    $cmd.CommandText = "RESTORE VERIFYONLY FROM DISK=N'$backupPath' WITH CHECKSUM"
    [void]$cmd.ExecuteNonQuery()
    Write-Host 'BACKUP_VERIFYONLY=SUCCESS'
}
finally { $master.Close() }

$sql = @"
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = @applyParameter;
DECLARE @sourceKey nvarchar(256)=N'212665b071bb47d9ba92cc587995a496';
DECLARE @pairedSourceKey nvarchar(256)=N'73c76f2c7fe942d3bacfc712f6e9c1eb';
DECLARE @actorId uniqueidentifier='4c153a46-2ad4-4c69-8688-b1b633886fe6';
DECLARE @now datetime2(3)=SYSUTCDATETIME();
DECLARE @newPersonId uniqueidentifier=NEWID();
DECLARE @newAccountId uniqueidentifier=NEWID();
DECLARE @oldAccountId uniqueidentifier;
DECLARE @buildingId nvarchar(64);
DECLARE @name nvarchar(160), @email nvarchar(254), @phone nvarchar(32), @whatsapp nvarchar(32), @photo nvarchar(2048);
DECLARE @residentRowsBefore int;

BEGIN TRANSACTION;
BEGIN TRY
    IF DB_NAME()<>N'BuildingManagement_DeepQA_20261120'
        THROW 51101,'Refusing to modify any database other than BuildingManagement_DeepQA_20261120.',1;
    IF DB_ID(N'BuildingManagement') IS NULL
        THROW 51102,'Legacy source database BuildingManagement is unavailable.',1;

    IF (SELECT COUNT(*) FROM [BuildingManagement].dbo.Users WHERE Uid=@sourceKey AND LOWER(LTRIM(RTRIM(Role)))=N'admin' AND IsActive=1 AND ISNULL(IsDisabled,0)=0)<>1
        THROW 51103,'The exact legacy admin source row is missing, inactive, disabled, or ambiguous.',1;
    IF (SELECT COUNT(*) FROM [BuildingManagement].dbo.Users WHERE Uid=@pairedSourceKey AND LOWER(LTRIM(RTRIM(Role)))=N'admin' AND IsActive=1 AND ISNULL(IsDisabled,0)=0)<>1
        THROW 51104,'The paired legacy admin source row is missing, inactive, disabled, or ambiguous.',1;

    IF (SELECT COUNT(*) FROM [BuildingManagement].dbo.BuildingAdmins WHERE AdminUid=@sourceKey)<>1
        THROW 51105,'The first admin does not have exactly one explicit BuildingAdmins link.',1;
    IF (SELECT COUNT(*) FROM [BuildingManagement].dbo.BuildingAdmins WHERE AdminUid=@pairedSourceKey)<>1
        THROW 51106,'The paired admin does not have exactly one explicit BuildingAdmins link.',1;

    SELECT @buildingId=CONVERT(nvarchar(64),ba.BuildingId),
           @name=LEFT(LTRIM(RTRIM(u.Name)),160),
           @email=LEFT(LTRIM(RTRIM(u.Email)),254),
           @phone=LEFT(NULLIF(LTRIM(RTRIM(u.Phone)),N''),32),
           @whatsapp=LEFT(NULLIF(LTRIM(RTRIM(u.Whatsapp)),N''),32),
           @photo=LEFT(NULLIF(LTRIM(RTRIM(u.PhotoUrl)),N''),2048)
    FROM [BuildingManagement].dbo.Users u
    JOIN [BuildingManagement].dbo.BuildingAdmins ba ON ba.AdminUid=u.Uid
    WHERE u.Uid=@sourceKey;

    IF EXISTS (
        SELECT 1 FROM [BuildingManagement].dbo.Users u
        JOIN [BuildingManagement].dbo.BuildingAdmins ba ON ba.AdminUid=u.Uid
        WHERE u.Uid=@pairedSourceKey
          AND (CONVERT(nvarchar(64),ba.BuildingId)=@buildingId OR u.Email=@email OR u.Uid=@sourceKey)
    ) THROW 51107,'The two source admin identities are not distinct by building/email/UID.',1;

    IF NOT EXISTS (SELECT 1 FROM dbo.Buildings WHERE Id=@buildingId)
        THROW 51108,'The exact source-linked target building does not exist.',1;
    IF NOT EXISTS (SELECT 1 FROM dbo.RoleDefinitions WHERE RoleKey=N'building-admin' AND IsActive=1)
        THROW 51109,'The building-admin role is not active.',1;
    IF NOT EXISTS (
        SELECT 1 FROM dbo.UserAccounts a
        JOIN dbo.UserRoleAssignments r ON r.AccountId=a.AccountId
        WHERE a.AccountId=@actorId AND a.AccountStatus=1 AND r.RoleKey=N'superadmin'
          AND r.RevokedAtUtc IS NULL AND r.ValidFromUtc<=@now AND (r.ValidToUtc IS NULL OR r.ValidToUtc>@now)
    ) THROW 51110,'The audit/review actor is not an active SuperAdmin.',1;

    IF (SELECT COUNT(*) FROM dbo.LegacyIdentityMap WHERE SourceSystem=N'legacy-sql' AND SourceTable=N'Users' AND SourceKey=@sourceKey AND MappingStatus=4 AND PersonId IS NULL AND AccountId IS NULL)<>1
        THROW 51111,'The unresolved source identity is not in the expected ManualReview state.',1;

    SELECT @oldAccountId=AccountId FROM dbo.LegacyIdentityMap
    WHERE SourceSystem=N'legacy-sql' AND SourceTable=N'Users' AND SourceKey=@pairedSourceKey
      AND MappingStatus=1 AND AccountId IS NOT NULL AND PersonId IS NOT NULL;
    IF @oldAccountId IS NULL
        THROW 51112,'The paired legacy identity does not resolve to exactly one linked target account.',1;

    IF (SELECT COUNT(*) FROM dbo.LegacyIdentityMap WHERE SourceSystem=N'legacy-sql' AND SourceTable=N'Users' AND AccountId=@oldAccountId AND MappingStatus IN (1,2))<>1
        THROW 51113,'The existing account is already mapped to multiple legacy Users identities.',1;

    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND ScopeType=1 AND ScopeBuildingId=@buildingId AND ScopeApartmentId IS NULL AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>1
        THROW 51114,'The existing account does not have exactly one active assignment for the first admin building.',1;

    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND ScopeType=1 AND ScopeBuildingId=(SELECT CONVERT(nvarchar(64),BuildingId) FROM [BuildingManagement].dbo.BuildingAdmins WHERE AdminUid=@pairedSourceKey) AND ScopeApartmentId IS NULL AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>1
        THROW 51115,'The existing account does not retain exactly one active assignment for the paired admin building.',1;

    IF EXISTS (SELECT 1 FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now) AND (ScopeType<>1 OR ScopeBuildingId NOT IN (@buildingId,(SELECT CONVERT(nvarchar(64),BuildingId) FROM [BuildingManagement].dbo.BuildingAdmins WHERE AdminUid=@pairedSourceKey)) OR ScopeApartmentId IS NOT NULL))
        THROW 51116,'The existing account has an unexpected active building-admin scope; manual review is required.',1;

    IF EXISTS (SELECT 1 FROM dbo.Persons WHERE PrimaryEmail=@email)
       OR EXISTS (SELECT 1 FROM dbo.UserAccounts WHERE NormalizedEmail=UPPER(@email))
        THROW 51117,'The source email already exists in target identity data; refusing duplicate account creation.',1;

    IF EXISTS (SELECT 1 FROM [BuildingManagement].dbo.Users a JOIN [BuildingManagement].dbo.Users b ON a.Uid=@sourceKey AND b.Uid=@pairedSourceKey WHERE ISNULL(a.Phone,N'')<>ISNULL(b.Phone,N'') OR ISNULL(a.Email,N'')=ISNULL(b.Email,N''))
        THROW 51118,'The paired source rows do not match the expected shared-phone/distinct-email evidence.',1;

    IF EXISTS (
        SELECT Permission FROM [BuildingManagement].dbo.UserPermissions WHERE Uid=@sourceKey
        EXCEPT SELECT Permission FROM [BuildingManagement].dbo.UserPermissions WHERE Uid=@pairedSourceKey
    ) OR EXISTS (
        SELECT Permission FROM [BuildingManagement].dbo.UserPermissions WHERE Uid=@pairedSourceKey
        EXCEPT SELECT Permission FROM [BuildingManagement].dbo.UserPermissions WHERE Uid=@sourceKey
    ) THROW 51119,'Legacy permission sets differ; do not apply a shared building-admin role profile automatically.',1;

    SELECT @residentRowsBefore=COUNT(*) FROM dbo.UserRoleAssignments
    WHERE AccountId=@oldAccountId AND RoleKey=N'resident' AND RevokedAtUtc IS NULL AND ValidFromUtc<=@now AND (ValidToUtc IS NULL OR ValidToUtc>@now);

    SELECT N'PREFLIGHT_OK' Result, @buildingId BuildingId, @oldAccountId ExistingAccountId,
           @newPersonId NewPersonId, @newAccountId NewAccountId, @residentRowsBefore ResidentRoleRowsPreserved,
           @Apply ApplyRequested;

    IF @Apply=0
    BEGIN
        ROLLBACK TRANSACTION;
        RETURN;
    END;

    INSERT dbo.Persons(PersonId,LegalName,DisplayName,PrimaryEmail,PrimaryPhone,Whatsapp,PhotoUrl,IsArchived,ArchivedAtUtc,CreatedAtUtc,UpdatedAtUtc)
    VALUES(@newPersonId,NULL,@name,@email,@phone,@whatsapp,@photo,0,NULL,@now,NULL);

    INSERT dbo.UserAccounts(AccountId,PersonId,AccountStatus,NormalizedEmail,ExternalProvider,ExternalSubject,SecurityStamp,LastLoginAtUtc,CreatedAtUtc,MustChangePin)
    VALUES(@newAccountId,@newPersonId,0,UPPER(@email),NULL,NULL,REPLACE(CONVERT(nvarchar(36),NEWID()),N'-',N''),NULL,@now,1);

    INSERT dbo.UserRoleAssignments
    (RoleAssignmentId,AccountId,RoleKey,ScopeType,ScopeBuildingId,ScopeApartmentId,ValidFromUtc,ValidToUtc,GrantedAtUtc,GrantedByAccountId,GrantReason,RevokedAtUtc,RevokedByAccountId,RevocationReason)
    VALUES(NEWID(),@newAccountId,N'building-admin',1,@buildingId,NULL,@now,NULL,@now,@actorId,
      N'Legacy identity separation: exact Users UID and explicit BuildingAdmins building link; separate pending account; no credential imported.',NULL,NULL,NULL);

    UPDATE dbo.UserRoleAssignments
    SET RevokedAtUtc=@now,RevokedByAccountId=@actorId,
        RevocationReason=N'Legacy admin scope separated to the dedicated account for its exact Users identity and explicit BuildingAdmins link.'
    WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND ScopeType=1
      AND ScopeBuildingId=@buildingId AND ScopeApartmentId IS NULL
      AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now);
    IF @@ROWCOUNT<>1 THROW 51121,'The old shared account building scope could not be revoked exactly once.',1;

    UPDATE dbo.LegacyIdentityMap
    SET PersonId=@newPersonId,AccountId=@newAccountId,MappingStatus=2,
        MatchMethod=N'owner-confirmed-separate-identity',
        EvidenceReference=CONCAT(N'legacy-sql:Users:',@sourceKey,N'; legacy-sql:BuildingAdmins:',@sourceKey,N'->',@buildingId,N'; paired distinct source UID/email:',@pairedSourceKey),
        ReviewReason=N'Separated into a dedicated pending account because the two legacy Users rows have distinct UIDs and email addresses, share only a phone number, and each has one explicit BuildingAdmins link. No PIN/credentials or Resident roles/occupancies were migrated or changed.',
        ReviewedAtUtc=@now,ReviewedByAccountId=@actorId,UpdatedAtUtc=@now
    WHERE SourceSystem=N'legacy-sql' AND SourceTable=N'Users' AND SourceKey=@sourceKey
      AND MappingStatus=4 AND PersonId IS NULL AND AccountId IS NULL;
    IF @@ROWCOUNT<>1 THROW 51122,'The unresolved identity map could not be updated exactly once.',1;

    INSERT dbo.AuditEvents
    (AuditEventId,OccurredAtUtc,ActorAccountId,ActorReference,BuildingId,EventCategory,EventType,ResourceType,ResourceReference,CorrelationId,Outcome,SafeDetailsJson,PreviousHash,EventHash)
    VALUES
    (NEWID(),@now,@actorId,CONVERT(nvarchar(160),@actorId),@buildingId,N'Identity',N'identity.legacy-admin.separated',N'UserAccount',CONVERT(nvarchar(200),@newAccountId),NULL,0,
     (SELECT @sourceKey sourceKey,@pairedSourceKey pairedSourceKey,@oldAccountId previousAccountId,@newPersonId personId,@newAccountId accountId,@buildingId buildingId,CAST(0 AS bit) credentialCreated,CAST(0 AS bit) residentRolesChanged,CAST(1 AS bit) requiresIndividualPinProvisioning FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),NULL,NULL),
    (NEWID(),@now,@actorId,CONVERT(nvarchar(160),@actorId),@buildingId,N'Identity',N'identity.legacy-admin.scope-revoked',N'UserAccount',CONVERT(nvarchar(200),@oldAccountId),NULL,0,
     (SELECT @sourceKey sourceKey,@pairedSourceKey retainedSourceKey,@oldAccountId accountId,@buildingId revokedBuildingId,CAST(1 AS bit) pairedBuildingScopeRetained,CAST(1 AS bit) residentRolesUnchanged FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),NULL,NULL);

    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@newAccountId AND RoleKey=N'building-admin' AND ScopeType=1 AND ScopeBuildingId=@buildingId AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>1
        THROW 51123,'The new account does not have exactly one active target building scope.',1;
    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND ScopeType=1 AND ScopeBuildingId=@buildingId AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>0
        THROW 51124,'The old account still has the separated building scope.',1;
    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'building-admin' AND ScopeType=1 AND ScopeBuildingId=(SELECT CONVERT(nvarchar(64),BuildingId) FROM [BuildingManagement].dbo.BuildingAdmins WHERE AdminUid=@pairedSourceKey) AND RevokedAtUtc IS NULL AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>1
        THROW 51125,'The paired account building scope was not preserved.',1;
    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments WHERE AccountId=@oldAccountId AND RoleKey=N'resident' AND RevokedAtUtc IS NULL AND ValidFromUtc<=@now AND (ValidToUtc IS NULL OR ValidToUtc>@now))<>@residentRowsBefore
        THROW 51126,'Existing Resident role assignments changed unexpectedly.',1;
    IF EXISTS (SELECT 1 FROM dbo.UserCredentials WHERE AccountId=@newAccountId)
        THROW 51127,'A credential was unexpectedly created for the pending account.',1;
    IF NOT EXISTS (SELECT 1 FROM dbo.UserAccounts WHERE AccountId=@newAccountId AND AccountStatus=0 AND MustChangePin=1)
        THROW 51128,'The new account is not in the expected pending PIN-enrollment state.',1;
    IF NOT EXISTS (SELECT 1 FROM dbo.LegacyIdentityMap WHERE SourceSystem=N'legacy-sql' AND SourceTable=N'Users' AND SourceKey=@sourceKey AND MappingStatus=2 AND PersonId=@newPersonId AND AccountId=@newAccountId AND ReviewedByAccountId=@actorId)
        THROW 51129,'The final separate identity mapping is inconsistent.',1;

    COMMIT TRANSACTION;
    SELECT N'REPAIR_COMMITTED' Result, @newPersonId PersonId, @newAccountId AccountId, @buildingId BuildingId, @residentRowsBefore ResidentRoleRowsPreserved;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
"@

$connection = [System.Data.SqlClient.SqlConnection]::new($connectionString)
try {
    $connection.Open()
    $cmd = $connection.CreateCommand()
    $cmd.CommandTimeout = 180
    $cmd.CommandText = $sql
    $parameter = $cmd.Parameters.Add('@applyParameter',[System.Data.SqlDbType]::Bit)
    $parameter.Value = [bool]$Apply
    $reader = $cmd.ExecuteReader()
    while ($reader.Read()) {
        $items = for ($i=0; $i -lt $reader.FieldCount; $i++) {
            if ($reader.IsDBNull($i)) { '' } else { $reader.GetValue($i).ToString() }
        }
        Write-Host ($items -join ' | ')
    }
    $reader.Close()
    if ($Apply) { Write-Host 'REPAIR_MODE=APPLY' } else { Write-Host 'REPAIR_MODE=DRY_RUN; NO DATABASE ROWS CHANGED' }
}
finally { $connection.Close() }
