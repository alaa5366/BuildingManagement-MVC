# Database maintenance (2026-12-21)

Applies to every deployed database (`BuildingManagement` in production and `BuildingManagement_RestoreTest` for tests).

## Routine

| Task | When | How |
|---|---|---|
| Verified backup | Before any maintenance | The application's scheduled encrypted backup or a SQL Server backup |
| Update statistics | Weekly, and after large imports/restores | `scripts/database/sql/Maintenance-IndexesAndStatistics.sql` |
| Index fragmentation review | Monthly | Same script (reorganizes 10–30%, rebuilds above 30%, only for indexes over 1000 pages) |
| Missing-index review | Monthly, or after a slow-report complaint | The report printed by the same script |
| Restore drill | Quarterly | Restore a backup into a separate database and run the SQL Server integration tests against it |

## Running the script

```
sqlcmd -S . -d BuildingManagement -E -i scripts/database/sql/Maintenance-IndexesAndStatistics.sql
```

Take a backup first. Index REBUILD is offline, so the table is locked while one index is rebuilt; run it in a
maintenance window. The script never drops or creates anything.

## Adding an index

1. Collect the suggestion from the missing-index report, together with the query that produced it.
2. Check whether an existing index already covers the same columns (`sys.indexes` / `sys.index_columns`).
3. Add it through an EF migration (so the test database and the model snapshot stay consistent), not by hand:
   `dotnet ef migrations add <Name> --project src\BuildingManagement.Web\BuildingManagementMVC.csproj`.
4. Run the SQL Server integration tests against a restored copy before deploying.

## Rules

- Never drop the retired legacy tables by hand; see `Legacy-Table-Retirement-Decision-2026-12-21.md`.
- Do not create indexes directly in SSMS on production; migrations own the schema.
- Do not run maintenance during an active restore.
