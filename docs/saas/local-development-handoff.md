# Local Development Handoff — SaaS Foundation

**Repository:** alaa5366/BuildingManagement-MVC  
**Feature branch:** feature/saas-single-db-tenant-foundation  
**Integration branch:** integration/saas-single-db-2026-11  
**Pull request:** https://github.com/alaa5366/BuildingManagement-MVC/pull/19  
**Current work:** additive SaaS platform model; no tenant runtime cutover.

## When the development PC is connected

Run these commands from PowerShell:

```powershell
Set-Location D:\Projects\BuildingManagement-MVC
git fetch origin
git status --short --branch
git switch feature/saas-single-db-tenant-foundation
git pull --ff-only origin feature/saas-single-db-tenant-foundation
dotnet restore BuildingManagementMvc.slnx
dotnet build BuildingManagementMvc.slnx --no-restore
dotnet test BuildingManagementMvc.slnx --no-build --logger "console;verbosity=minimal"
git diff --check
```

If the solution file is not recognized by the installed SDK/tooling, inspect the repository's current solution file before substituting another path. Do not reset, clean, or discard unrelated local changes.

## Expected first local review

1. Review Data/SaasEntities.cs and Data/SaasModelConfiguration.cs.
2. Review the AppDbContext additions and SaasModelConfigurationTests.
3. Run the existing full test suite; do not rely only on the new focused test.
4. Generate the EF migration locally only after the model compiles:
   
   ```powershell
   dotnet ef migrations add SaasPlatformFoundation --project src\BuildingManagement.Web\BuildingManagementMVC.csproj --startup-project src\BuildingManagement.Web\BuildingManagementMVC.csproj
   ```

5. Inspect the generated migration and model snapshot. Confirm that it creates only the new SaaS platform tables, indexes and constraints. It must not alter or drop existing business tables, keys, finance records or data.
6. Apply the migration only to the explicitly selected local development/test database. Set the local test connection string in the process environment or user secrets; never paste credentials into Git or this document.
   
   ```powershell
   dotnet ef database update --project src\BuildingManagement.Web\BuildingManagementMVC.csproj --startup-project src\BuildingManagement.Web\BuildingManagementMVC.csproj
   ```

7. Repeat migration rehearsal against the dedicated local migration-test copy, then run the full test suite again.

## Strict safeguards

- Do not point either EF command at the real production database.
- Do not use the MonsterASP.NET connection string during local validation.
- Do not run migrations on MonsterASP.NET as part of this branch.
- Do not add mandatory TenantId filters or backfill current buildings until the full data-ownership inventory and direct-SQL review are complete.
- The current implementation does not yet provide customer isolation, trial enforcement, payment approval or production licensing. It is the platform data-model foundation only.
- Keep the feature PR in Draft until local build/tests and migration review are complete.


## Continuation handoff — 2026-11-24

All work continues directly on the sole `main` branch. No feature or integration branches are to be created.

Recent committed work includes four-language localization for the main customer and platform workflows, expanded customer-facing Help, SQL Server tenant membership and billing concurrency locks, deterministic subscription ordering, monotonic replacement subscription timestamps, and a canonical resident identity fix for stable QR login. The stable QR SQL integration test has been added but still needs to be executed after local Desktop Commander access resumes.

When the authorized local workstation is available, synchronize the local checkout with `origin/main` after confirming that the pending local changes are represented by the remote commits, then run:

- `dotnet build .\\src\BuildingManagement.Web\BuildingManagementMVC.csproj --configuration Release --no-restore`
- `dotnet test .\\BuildingManagementMvc.slnx --configuration Release --no-restore`
- `dotnet build .\Tests\BuildingManagement.Tests\BuildingManagement.Tests.csproj --configuration Release --no-restore`
- Run the SQL Server integration project against each of `BuildingManagement_RestoreTest`, `BuildingManagement_DeepQA_20261120` and `BM_QA_MFA_20261121` using a temporary `BM_SQLSERVER_TEST_CONNECTION` value. The suite currently has eight tests, including stable QR login/session revalidation; report only results actually executed.

Continue the remaining four-language visual audit for legacy building/resident, wallet/finance, maintenance, QR, reports, backup/restore, notification and operational screens. Continue the tenant ownership inventory and action-level authorization review without introducing global query filters or broad backfills before the inventory is complete. Design a controlled legacy Cloudinary receipt migration and validation report, but do not mutate production Cloudinary assets or production data without a separate explicit authorization. Do not deploy to MonsterASP or apply production migrations as part of QA work.
