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
   dotnet ef migrations add SaasPlatformFoundation --project BuildingManagementMVC.csproj --startup-project BuildingManagementMVC.csproj
   ```

5. Inspect the generated migration and model snapshot. Confirm that it creates only the new SaaS platform tables, indexes and constraints. It must not alter or drop existing business tables, keys, finance records or data.
6. Apply the migration only to the explicitly selected local development/test database. Set the local test connection string in the process environment or user secrets; never paste credentials into Git or this document.
   
   ```powershell
   dotnet ef database update --project BuildingManagementMVC.csproj --startup-project BuildingManagementMVC.csproj
   ```

7. Repeat migration rehearsal against the dedicated local migration-test copy, then run the full test suite again.

## Strict safeguards

- Do not point either EF command at the real production database.
- Do not use the MonsterASP.NET connection string during local validation.
- Do not run migrations on MonsterASP.NET as part of this branch.
- Do not add mandatory TenantId filters or backfill current buildings until the full data-ownership inventory and direct-SQL review are complete.
- The current implementation does not yet provide customer isolation, trial enforcement, payment approval or production licensing. It is the platform data-model foundation only.
- Keep the feature PR in Draft until local build/tests and migration review are complete.
