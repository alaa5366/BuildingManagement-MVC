# Legacy paths inventory

The target-schema redesign replaced the old aggregates with canonical identity, ledger and tenant models.
Some bridges keep legacy data readable or old routes working during the transition. This page is the
authoritative inventory: every entry lists its evidence, why it still exists, the exit criteria and a
**proposed** removal target.

> The dates below are proposals, not commitments. Removing a path needs the owner's approval and, where
> data is involved, a verified backup of the affected database.

| # | Legacy path | Evidence | Why it still exists | Exit criteria | Proposed target |
|---|---|---|---|---|---|
| 1 | `LegacyIdentityMap` (entity, service, backup collection) | `Data/IdentityEntities.cs` (`LegacyIdentityMapEntity`), `AppDbContext.cs:140`, `Services/Identity/Governance/LegacyIdentityMappingService.cs`, `Services/Identity/Residents/ResidentsService.cs:128`, `Services/Backup/BackupService.cs:138` | Human-reviewed mapping of old `Users`/`Residents` rows to canonical accounts; unresolved rows stay explicitly unresolved | Every legacy row has a reviewed disposition and the map is archive-only | Q2 2027 |
| 2 | `ResidentsService.Migration` (legacy apartment owner/contact fields and apartment PINs) | `Services/Identity/Residents/ResidentsService.Migration.cs:13,208-226` | Rebuilds canonical occupancy and hashes legacy apartment PINs onto shared accounts | All production apartments are canonical and no apartment PIN column value remains | Q2 2027 |
| 3 | Legacy columns `Apartment.Pin`, `Building.AdminPin` | `Data/Entities.cs:33,217`; zeroed by `Data/BuildingSqlMapper.cs:170,198,388,456`; rejected as an auth alias by `ResidentsService.Pin.cs:22` | The columns still exist in the SQL schema; the app never reads them for authentication | Columns dropped by a migration after #2 completes | Q2 2027 |
| 4 | Plaintext PIN comparison switch `Auth:AllowLegacyPlainPins` | `Program.cs:68`, `Services/Security/SecretVerifier.cs:33,109` | Emergency switch, off by default, for a database that still stores plaintext credentials | A scan shows no plaintext credentials; the switch and its branch are deleted | Q1 2027 |
| 5 | Legacy AES-CBC decryption | `Services/Security/EncryptionService.cs:92-108` | Reads ciphertext written before the AES-GCM envelope | All encrypted blobs have the GCM envelope (verified by an offline scan) | Q1 2027 |
| 6 | Legacy backup collection identifiers | `Services/Backup/ScheduledBackupService.cs:19-20`, `Services/Backup/BackupService.cs:66,138` | Older backup archives stored collection names that now span multiple tables | No backup older than the retention window uses the old names | Q1 2027 |
| 7 | `legacySuperAdminSecurityStamp` claim | `Controllers/AccountController.cs:216`, `Controllers/ImpersonationController.cs:250,333,385` | Preserves the security stamp when impersonation is restored | Impersonation restore reads the canonical stamp only | Q1 2027 |
| 8 | Legacy redirects and compatibility routes | `Controllers/AdminsController.cs:45` (`/Admins` opens the unified inventory), `Controllers/AdminResidentsController.cs:311` (direct PIN change redirects to enrollment), `Services/Settings/SettingsService.Updates.cs:388` (resident profile update) | Old links and bookmarks keep working | Usage logs show no traffic for a full release cycle | Q1 2027 |
| 9 | Legacy monthly finance aggregates | Still reachable through `WalletService` from the mobile legacy endpoint (`Services/Mobile/Core/MobileApiRegistration.BuildingManagement1.cs:78-79`), `Services/Finance/RevenuesService.cs`, `Services/Finance/ExpensesService.cs` and `Services/Buildings/ApartmentLifecycleService.cs`; the web flows use the `Target*` services (`Services/Finance/TargetWalletReadService.cs:11`) | The ledger (`LedgerPostingService`) is the source of truth, but some mobile and lifecycle flows still read the old aggregates | Every read goes through the target ledger services and the mobile endpoint is versioned away | Q3 2027 |
| 10 | `PresenceSession.LegacyUid` | `Data/OperationalEntities.cs:8` | Kept as a reference from old presence sessions | Presence data is cleared on the next maintenance window | Q1 2027 |
| 11 | Legacy finance comparison tooling | `Data/FinanceEntities.cs:195-200` (`SourceSystem = "legacy-sql"`), `TargetDepositWorkflowService`, `TargetExpenseRevenueWorkflowService` tests | Verifies that target and legacy calculations agree before #9 removes the legacy aggregates | #9 is complete | With #9 |
| 12 | Legacy schema reference tests (test-only) | `Tests/BuildingManagement.Tests/LegacySchemaReferenceTests.cs` | Keeps the old schema names documented while any of the above still exists | Deleted together with entry #1 | With #1 |

## Rules while an entry still exists

- Do not add new behavior to a legacy path; new work goes into the target service.
- Before changing one, trace the controller action to the actual service and data dependency.
- When an entry is removed, delete its row here and, if it held data, document the migration in the same pull request.
