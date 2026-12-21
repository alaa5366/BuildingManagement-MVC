# Legacy table retirement decision (2026-12-21)

Status: accepted. Owner: platform team.

## Context

The target-schema cutover moved the application to the new identity and finance tables. Twenty-three
retired tables are still physically present in the database because they are part of the migration
history:

`Users`, `UserPermissions`, `BuildingAdmins`, `Expenses`, `Revenues`, `MonthlyApartmentShares`,
`Deposits`, `DepositEditHistory`, `WalletAdjustments`, `AuditLog`, `Notifications`, `PollVotes`,
`MaintenanceRecords`, `QrTokens`, `QrUsages`, `Presence`, `GlobalSettings`,
`ScheduledBackupSettings`, `BackupHistory`, `SyncPendingChanges`, `Residents`, `Dvrs`, `Cameras`.

## What is already guaranteed

- `AppDbContext` does not map them and exposes no `DbSet` for them.
- `LegacySchemaReferenceTests.AppDbContext_DoesNotMapRetiredTablesOrExposeLegacyDbSets` fails if a retired
  table is mapped again.
- `LegacySchemaReferenceTests.LegacySqlAuthenticationAndStoreImplementationsAreNotPresent` searches the
  whole repository (recursively) for the retired store/auth classes.
- No runtime code reads or writes them.

## Decision

Keep the physical tables for now. Do **not** drop them manually in SSMS and do not re-map them.

Reasons:

1. They are owned by EF migration history; an ad-hoc drop makes future migration runs and schema
   comparisons inconsistent.
2. The backup/restore format references collections by name; removing tables needs a coordinated review
   of the restore contract.
3. Foreign keys and views may depend on them; drop order must be verified.
4. Any drop must be rehearsed on a restored copy, not on production directly.

## Required steps before dropping them

1. Take and verify a full encrypted backup, and complete a restore drill on a separate database.
2. Inventory dependencies (`sys.foreign_keys`, `sys.sql_expression_dependencies`) against the retired list.
3. Write a hand-reviewed EF migration with `DropTable` calls in dependency order (and update the snapshot
   only if anything is still mapped), or a versioned SQL script kept next to the other database scripts.
4. Run the complete test suite (SQL Server integration tests included) against a restored copy after the drop.
5. Apply it in a maintenance window with a tested rollback (restore).

Until then, treat these tables as read-only historical data that must not be queried by the application.
