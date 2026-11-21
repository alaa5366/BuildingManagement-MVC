[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [Guid]$AccountId,
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'
$database = 'BuildingManagement_DeepQA_20261120'
$server = '(localdb)\MSSQLLocalDB'
$backup = 'C:\Users\alaa5\BuildingManagement_DeepQA_20261120_pre_unified_admin_scope_20261121.bak'
$actorId = [Guid]'4c153a46-2ad4-4c69-8688-b1b633886fe6'

if (-not (Test-Path -LiteralPath $backup)) { throw 'Verified pre-change backup is missing.' }
Invoke-Sqlcmd -ServerInstance $server -Database master -Query "RESTORE VERIFYONLY FROM DISK=N'$backup' WITH CHECKSUM" -QueryTimeout 0 | Out-Null

$applyValue = [int][bool]$Apply
$sql = @"
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @Apply bit = $applyValue;
DECLARE @AccountId uniqueidentifier = '$AccountId';
DECLARE @ActorId uniqueidentifier = '$actorId';
DECLARE @Now datetime2(3) = SYSUTCDATETIME();
DECLARE @BeirutId nvarchar(64) = (SELECT Id FROM dbo.Buildings WHERE BuildingNumber=N'BLD-001');
DECLARE @NoorId nvarchar(64) = (SELECT Id FROM dbo.Buildings WHERE BuildingNumber=N'BLD-002');
DECLARE @OldAssignmentId uniqueidentifier;
DECLARE @NewAssignmentId uniqueidentifier = NEWID();
DECLARE @AuditId uniqueidentifier = NEWID();

IF DB_NAME() <> N'$database' THROW 51201, 'Wrong database; refusing repair.', 1;
IF @BeirutId IS NULL OR @NoorId IS NULL OR @BeirutId=@NoorId THROW 51202, 'Expected buildings are missing or ambiguous.', 1;
IF (SELECT COUNT(*) FROM dbo.UserAccounts WHERE AccountId=@AccountId AND AccountStatus=1 AND MustChangePin=1) <> 1
    THROW 51203, 'Target account is not the expected active PIN-change account.', 1;
IF NOT EXISTS (
    SELECT 1 FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'building-admin' AND ScopeType=1
      AND ScopeBuildingId=@NoorId AND ScopeApartmentId IS NULL AND RevokedAtUtc IS NULL
      AND ValidFromUtc<=@Now AND (ValidToUtc IS NULL OR ValidToUtc>@Now))
    THROW 51204, 'Target account does not have the expected active Al Noor admin scope.', 1;
IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'resident' AND ScopeType=2
      AND ScopeBuildingId=@NoorId AND RevokedAtUtc IS NULL
      AND ValidFromUtc<=@Now AND (ValidToUtc IS NULL OR ValidToUtc>@Now)) <> 4
    THROW 51205, 'Expected four active Al Noor resident apartment scopes were not found.', 1;
IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'resident' AND ScopeType=2
      AND ScopeBuildingId=@BeirutId AND RevokedAtUtc IS NULL
      AND ValidFromUtc<=@Now AND (ValidToUtc IS NULL OR ValidToUtc>@Now)) <> 1
    THROW 51206, 'Expected one active Beirut resident apartment scope was not found.', 1;
IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'building-admin' AND ScopeType=1
      AND ScopeBuildingId=@BeirutId AND ScopeApartmentId IS NULL
      AND RevokedAtUtc IS NOT NULL
      AND RevocationReason LIKE N'Legacy admin scope separated%') <> 1
    THROW 51207, 'The exact previously separated Beirut admin assignment was not found.', 1;
IF EXISTS (
    SELECT 1 FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'building-admin' AND ScopeType=1
      AND ScopeBuildingId=@BeirutId AND ScopeApartmentId IS NULL AND RevokedAtUtc IS NULL
      AND ValidFromUtc<=@Now AND (ValidToUtc IS NULL OR ValidToUtc>@Now))
    THROW 51208, 'Beirut admin scope is already active; refusing duplicate grant.', 1;
IF NOT EXISTS (
    SELECT 1 FROM dbo.UserAccounts a
    JOIN dbo.UserRoleAssignments r ON r.AccountId=a.AccountId
    JOIN dbo.RoleDefinitions d ON d.RoleKey=r.RoleKey
    WHERE a.AccountId=@ActorId AND a.AccountStatus=1 AND r.RoleKey=N'superadmin'
      AND d.IsActive=1 AND r.ScopeType=0 AND r.ScopeBuildingId IS NULL
      AND r.ScopeApartmentId IS NULL AND r.RevokedAtUtc IS NULL
      AND r.ValidFromUtc<=@Now AND (r.ValidToUtc IS NULL OR r.ValidToUtc>@Now))
    THROW 51209, 'Audit actor is not an active SuperAdmin.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.RoleDefinitions WHERE RoleKey=N'building-admin' AND IsActive=1)
    THROW 51210, 'Building-admin role is not active.', 1;

SELECT N'PREFLIGHT_OK' AS Result, N'Beirut' AS RestoredBuilding, N'Al Noor' AS ExistingAdminBuilding,
       2 AS ExpectedAdminScopes, 4 AS AlNoorResidentScopes, 1 AS BeirutResidentScope,
       @Apply AS ApplyRequested;

IF @Apply=0 RETURN;

BEGIN TRANSACTION;
BEGIN TRY
    SELECT @OldAssignmentId=RoleAssignmentId
    FROM dbo.UserRoleAssignments
    WHERE AccountId=@AccountId AND RoleKey=N'building-admin' AND ScopeType=1
      AND ScopeBuildingId=@BeirutId AND ScopeApartmentId IS NULL
      AND RevokedAtUtc IS NOT NULL
      AND RevocationReason LIKE N'Legacy admin scope separated%';

    INSERT dbo.UserRoleAssignments
    (RoleAssignmentId,AccountId,RoleKey,ScopeType,ScopeBuildingId,ScopeApartmentId,
     ValidFromUtc,ValidToUtc,GrantedAtUtc,GrantedByAccountId,GrantReason,
     RevokedAtUtc,RevokedByAccountId,RevocationReason)
    VALUES
    (@NewAssignmentId,@AccountId,N'building-admin',1,@BeirutId,NULL,
     @Now,NULL,@Now,@ActorId,
     N'Owner-confirmed unified admin account for Beirut and Al Noor; resident scopes preserved.',
     NULL,NULL,NULL);

    INSERT dbo.AuditEvents
    (AuditEventId,OccurredAtUtc,ActorAccountId,ActorReference,BuildingId,EventCategory,
     EventType,ResourceType,ResourceReference,CorrelationId,Outcome,SafeDetailsJson,
     PreviousHash,EventHash)
    VALUES
    (@AuditId,@Now,@ActorId,CONVERT(nvarchar(160),@ActorId),@BeirutId,N'Identity',
     N'identity.admin-scope.owner-confirmed-restored',N'UserAccount',CONVERT(nvarchar(200),@AccountId),
     NULL,0,
     (SELECT @AccountId AS accountId,@BeirutId AS restoredBuildingId,@NoorId AS retainedBuildingId,
             @OldAssignmentId AS priorRevokedAssignmentId,@NewAssignmentId AS newAssignmentId,
             CAST(1 AS bit) AS ownerConfirmedUnifiedAccount,CAST(5 AS int) AS residentScopesPreserved
      FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),
     NULL,NULL);

    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments
        WHERE AccountId=@AccountId AND RoleKey=N'building-admin' AND ScopeType=1
          AND ScopeBuildingId IN (@BeirutId,@NoorId) AND ScopeApartmentId IS NULL
          AND RevokedAtUtc IS NULL AND ValidFromUtc<=@Now
          AND (ValidToUtc IS NULL OR ValidToUtc>@Now)) <> 2
        THROW 51211, 'Postcondition failed: expected exactly two active admin scopes.', 1;
    IF (SELECT COUNT(*) FROM dbo.UserRoleAssignments
        WHERE AccountId=@AccountId AND RoleKey=N'resident' AND ScopeType=2
          AND RevokedAtUtc IS NULL AND ValidFromUtc<=@Now
          AND (ValidToUtc IS NULL OR ValidToUtc>@Now)) <> 5
        THROW 51212, 'Postcondition failed: resident scopes changed.', 1;
    IF (SELECT COUNT(*) FROM dbo.AuditEvents WHERE AuditEventId=@AuditId) <> 1
        THROW 51213, 'Audit event was not recorded.', 1;

    COMMIT TRANSACTION;
    SELECT N'REPAIR_COMMITTED' AS Result,N'Beirut' AS RestoredBuilding,N'Al Noor' AS ExistingAdminBuilding,
           2 AS ActiveAdminScopes,4 AS AlNoorResidentScopes,1 AS BeirutResidentScope,
           @NewAssignmentId AS NewRoleAssignmentId,@AuditId AS AuditEventId;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
"@

Invoke-Sqlcmd -ServerInstance $server -Database $database -Query $sql -QueryTimeout 0 | Format-Table -AutoSize
if ($Apply) { Write-Host 'REPAIR_MODE=APPLY' } else { Write-Host 'REPAIR_MODE=DRY_RUN; NO DATABASE ROWS CHANGED' }
