# Production database deployment — AddSaasDemoRequests

Target migration: `20261125034603_AddSaasDemoRequests` (EF Core 8.0.10).

SQL file: `20261125_AddSaasDemoRequests.sql`.

## Before execution

1. The production database name supplied by the user is `db79183`. Confirm the SQL Server instance and verify that this is the intended production database before execution.
2. Take and verify a fresh production database backup. Confirm the restore procedure is available.
3. The SQL file is preconfigured with `@ExpectedProductionDatabase = N'db79183'`. Do not change this guard unless the deployment owner confirms a different target.
4. Connect to database `db79183` on the verified production SQL Server instance in SSMS. The script prints `@@SERVERNAME` and `DB_NAME()` and refuses to continue unless the selected database exactly matches `db79183`.
5. Confirm `dbo.__EFMigrationsHistory` exists and contains predecessor migration `20261125002010_SaasQuarterlySemiAnnualBilling`. If not, stop and review the production migration history; do not bypass the guard.
6. Review the script, then execute it only after explicit production-change approval. It uses a transaction and rolls back on error.
7. Verify that `dbo.DemoRequests`, `PK_DemoRequests`, `IX_DemoRequests_Email`, `IX_DemoRequests_Status_Submitted`, and migration history row `20261125034603_AddSaasDemoRequests` exist.

## Scope and safeguards

- Adds only `dbo.DemoRequests`, its primary/check constraints, two nonclustered indexes, and the EF migration-history row.
- Does not update, delete, truncate, or drop existing application data or tables.
- Refuses SQL Server system databases, `BuildingManagement_RestoreTest`, an unset production database name, and a database-name mismatch.
- Refuses a missing EF history table or predecessor migration, and refuses inconsistent states where the table and migration-history row disagree.
- Re-running after a successful application is idempotent: the table/index/history creation blocks are skipped.

## Important

This script has **not** been executed against production. The production database name `db79183` is configured in the script from the name supplied by the user; the SQL Server instance and production target still require independent verification before execution. Do not run `dotnet ef database update` against production as a substitute for reviewing this script.
