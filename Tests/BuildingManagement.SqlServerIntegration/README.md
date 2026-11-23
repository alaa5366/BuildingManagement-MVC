# SQL Server integration tests

These tests exercise real SQL Server transactions, foreign keys, tenant ownership checks and optimistic concurrency. They are restricted in code to the three approved local QA databases:

- `BuildingManagement_RestoreTest`
- `BuildingManagement_DeepQA_20261120`
- `BM_QA_MFA_20261121`

Set `BM_SQLSERVER_TEST_CONNECTION` to the connection string for one of those databases after confirming the database has the current application migrations. The `SqlServerFact` guard skips the tests if the variable is missing, invalid, or points to any other database. Do not bypass the guard or use production/MonsterASP credentials.

PowerShell:

    $env:BM_SQLSERVER_TEST_CONNECTION = '<connection string for one approved local QA database>'
    dotnet test .\Tests\BuildingManagement.SqlServerIntegration\BuildingManagement.SqlServerIntegration.csproj --configuration Release
    Remove-Item Env:BM_SQLSERVER_TEST_CONNECTION

The suite currently covers:

- SQL Server backup/restore round trip and rollback after a later collection violates a foreign key.
- Two independent `AppDbContext` instances updating the same building: the stale second write must throw `DbUpdateConcurrencyException` through the real SQL Server `rowversion`.
- Tenant feature authorization rejecting a signed tenant claim when the selected building belongs to a different tenant.

These tests create uniquely named fixture rows and remove only those fixtures. No migrations are applied by the test command.
