# Testing

```
dotnet test Tests/BuildingManagement.Tests
```

Stop the running application first; it locks the files in `bin`.

The test project (`Tests/BuildingManagement.Tests`) is excluded from the web project and is never published.

| Area | Test files |
|---|---|
| Wallet and money | `WalletServiceTests`, `WalletServiceTransactionsTests` |
| Residents, users, admins | `ResidentsServiceTests`, `ResidentsServiceSetPinTests`, `UsersServiceTests` |
| Security helpers | `SecretVerifierTests`, `EncryptionServiceTests`, `SecurityHardeningTests`, `QrSecurityServiceTests`, `KeyedLockTests` |
| OCR | `TransactionParserTests`, `TransactionParserFallbackTests` |
| Backup and restore | `BackupServiceTests`, `BackupRestorePersistenceTests` |
| Other services | `BuildingsServiceTests`, `ExpensesRevenuesServiceTests`, `MaintenanceServiceTests`, `NotificationsServiceTests`, `PollsServiceTests`, `WhatsAppTemplateServiceTests`, `AuthHelpersTests` |
| Controllers | `InvoiceControllerTests` + `InvoiceControllerIntegrationTests` (verification, role guards, QR/PDF end to end), `AdminAptsControllerTests` (incl. the apartment lifecycle), `AdminResidentsControllerTests`, `BuildingsControllerTests`, `WalletControllerTests`, `ResidentWalletControllerTests`, `AccountControllerMfaTests`, `AccountControllerMfaFlowTests` (two-factor session flows), `AccountControllerLoginTests` (sign-in entry points and role context selection), `SettingsControllerTests`, `AuditLogControllerTests`, `ApplicationLogsControllerTests`, `TenantBillingControllerTests`, `MaintenanceControllerTests`, `DvrsControllerTests`, `CamerasControllerTests`, `ImpersonationControllerTests` |
| Mobile API | `MobileApiIntegrationTests` (JWT flows against SQL Server), `MobileApiEndpointAuthorizationTests` (sweeps every mapped endpoint: protected ones must answer 401 anonymously, anonymous ones must be allow-listed), `MobileAuthSessionIntegrationTests` (refresh rotation, replay rejection, logout revocation), `MobileBuildingManagementIntegrationTests`, `MobileSettingsIntegrationTests`, `MobileMfaSettingsIntegrationTests`, `MobileServicesGuardsIntegrationTests`, `MobileFinanceGuardsIntegrationTests`, `MobileMediaGuardsIntegrationTests`, `MobileDepositGuardsIntegrationTests`, `MobileInvoiceIntegrationTests` |
| Other services | `BuildingsServiceTests`, `ExpensesRevenuesServiceTests`, `MaintenanceServiceTests`, `NotificationsServiceTests`, `PollsServiceTests`, `WhatsAppTemplateServiceTests`, `AuthHelpersTests`, `ApartmentOwnershipServiceTests`, `ResidentsServiceMigrationDryRunTests` |
| Backup and import | `BackupServiceTests`, `BackupControllerExcelTests` (template download, rejected uploads and the import rollback), `BackupControllerExportTests` (JSON/Excel exports never contain credentials) |
| Project rules | `ControllerAuthorizationTests`, `SourceIntegrityTests`, `SourceFileSizeTests`, `DocumentationCoverageTests`, `ServiceAreaBoundaryTests` (Finance/Tenancy/Identity only reference each other through interfaces) |

### Files added by the parallel coverage wave

A parallel wave of subagents added ~199 new test files (the full web suite is now 3385 tests, all passing). They cover the Account, Admin, Buildings, Cameras, Dvrs, Backup, SqlMapper, Qr/WhatsApp/Ocr/Cloudinary/Hls/stream-token, Identity, LanguageAdmin, Maintenance, Residents, ResidentWallet, TenantBilling, Settings, TestInfrastructure, Wallet and Mobile API surfaces. Each file is named after the surface it covers (for example `AccountMfaSetupCoverageS20Tests`, `MobileFinanceExpenseCoverageS02Tests`).

The *project rules* tests read the source files and protect conventions: every action is protected or explicitly anonymous,
no comment hides an attribute, and every public type and controller/service method has XML documentation.

Database-backed behavior that needs SQL Server features (raw SQL, `ExecuteUpdate`) is not covered by the in-memory provider
and should be tested against a real test database.

## Coverage goal

The long-term target is **80% line coverage** for the web assembly, excluding generated code (migrations, Razor
generated views and `.resx` resource classes). The floor is currently **80%** (the default in `scripts/tools/check-coverage.ps1`); the CI job that has no SQL Server
pins it to 65 explicitly because it measures lower (~65.8% there, because the SQL-backed integration tests are skipped).
A local coverage run measures ~91%. Raise the floor from a run in the environment that enforces it. The largest uncovered areas are:

1. `MobileApiRegistration` minimal-API endpoints (best covered by integration tests through a `WebApplicationFactory`).
2. Controller actions (thin, but numerous).
3. Startup wiring and PDF/OCR adapters.

When adding tests, prefer behavior-level integration tests for those areas over testing constants.

## JavaScript dispatcher tests

The `data-action` dispatcher in `wwwroot/js/site.js` has its own Node test suite (jsdom, no browser or database needed):

```
cd Tests/JavaScript
npm install
npm test
```

It covers the event-routing rules that caused a real regression: `<select>` and month inputs act on `change` only (a click
must not submit or navigate), and a bubbled `change` inside a form-level `confirm` must not re-run the confirmation.
The CI workflow runs it on every push and pull request.

### Browser smoke tests (Playwright)

Real-browser smoke tests live in `Tests/JavaScript/e2e` and are skipped unless a running application is available:

```
cd Tests/JavaScript
npm install
npx playwright install chromium
$env:E2E_SMOKE = "1"
$env:E2E_BASE_URL = "https://localhost:7443"
$env:E2E_PHONE = "01000000099"   # a seeded resident
$env:E2E_PIN = "123456"
npm run test:e2e
```

They sign in through the unified login form and check that the resident-wallet month filter does not submit on click
but submits on change. Use `E2E_STORAGE_STATE=auth.json` instead of credentials to reuse an authenticated session
(created with `npx playwright codegen --save-storage=auth.json <base URL>`). Without `E2E_SMOKE=1` the suite is
skipped, so the normal unit-test step stays fast and database-free.

The app must run over HTTPS outside Development (secure cookies), with a reachable database. To prepare a
disposable local database:

```
# 1. Schema (needs the encryption secret only)
dotnet ef database update --connection "Server=.;Database=BM_Playwright_E2E;Trusted_Connection=True;TrustServerCertificate=True"

# 2. Resident, tenant, membership and a wallet subscription (never point this at a real database)
$env:E2E_SEED_CONNECTION = "Server=.;Database=BM_Playwright_E2E;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test Tests/BuildingManagement.Tests --filter E2ESeedTests
```

`E2ESeedTests` is a no-op unless `E2E_SEED_CONNECTION` is set. The seeded resident is `01000000099` with PIN `123456`
(its `MustChangePin` flag is cleared so the browser test is not diverted to the mandatory PIN-change page).
Locally, both `BM_SQLSERVER_TEST_CONNECTION` (integration tests) and `E2E_SEED_CONNECTION` (browser tests) can point at
the existing `BuildingManagement_RestoreTest` database, with the application started against it, so no extra database
is needed; CI uses throwaway SQL Server container databases instead.

The seeded platform SuperAdmin has a deterministic authenticator enrollment (a fixed test-only TOTP secret), so
MFA-required platform permissions are exercised end to end instead of being asserted as forbidden.

#### Point the application at the E2E database

Configuration precedence is the standard .NET one: `appsettings` files, then user-secrets (Development only), then
environment variables, then the command line. So `ConnectionStrings__Default` overrides a `ConnectionStrings:Default`
user-secret. Still confirm which database the running application really uses before trusting a result (for example
from SQL Server's `sys.dm_exec_sessions`, program name `EFCore%`). `Program.cs` must not call `AddUserSecrets` itself;
`StartupConfigurationTests` guards that.

The scheduled backup job (it takes a backup and applies the retention policy, which can delete the oldest backup files)
is **off by default in Development** and on everywhere else. Set `Backup:Scheduler:Enabled` to `true` or `false` to override it. Even so, treat starting the application as a write to whichever database it connects to.

#### Continuous integration

The `sql-server-and-browser-tests` job in `.github/workflows/dotnet-ci.yml` starts a throwaway SQL Server container,
creates `BuildingManagement_RestoreTest` (an approved QA name) and `BM_Playwright_E2E` from the migrations, runs the
SQL Server integration tests and **fails if any of them is skipped**, seeds the E2E database, starts the application on
`http://localhost:5080` with throwaway secrets taken from environment variables, and runs the Playwright smoke tests.
