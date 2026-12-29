# Final Webâ€“Mobile Functional Parity Matrix

**Review date:** 2026-12-29
**Repository:** `alaa5366/BuildingManagement-MVC`
**Branch / revision:** `main` / `cbbeff2 Complete mobile workflow parity and coverage`
**Review mode:** source inventory + route/page/test inspection. No production changes, migrations, commits, pushes, or deployments were performed.

## 1. Executive decision

**Parity is not certified yet.** The repository contains broad mobile coverage, but the evidence gathered in this review does not prove every web action has an equivalent mobile workflow with identical authorization, tenant/building scoping, persistence, error handling, and localization.

Observed repository inventory:
- 48 MVC controller source files.
- 40 MAUI XAML pages under `src/BuildingManagement.Mobile/Pages`.
- 185 mobile endpoint mapping declarations under `Services/Mobile`.
- 434 C# test source files under `Tests` (including shared fixtures and support files; this is not a count of executed tests).
- The working tree was clean and `main` matched `origin/main` at the inspected revision.

These counts show breadth, not parity. One web controller may expose several actions and one mobile page may call several endpoints; counts cannot establish one-to-one coverage.

## 2. Status definitions

| Status | Meaning |
|---|---|
| COMPLETE (source) | A corresponding mobile page/client/API path was located. End-to-end equivalence is not implied unless explicitly tested. |
| PARTIAL / VERIFY | Some mobile capability exists, but at least one web action, state transition, authorization case, or end-to-end test remains unverified. |
| INTENTIONAL WEB-ONLY | Kept on web by design; not counted as a mobile defect if the business owner accepts the exception. |
| NOT PROVEN | Source inventory did not establish a reliable mobile equivalent or a successful end-to-end test. |
| BLOCKED | The relevant test could not be completed in this review. |

## 3. Resident functional matrix

| Web capability / controller area | Mobile surface / API evidence | Status | Required proof / remaining work |
|---|---|---|---|
| Resident home and dashboard â€” `ResidentHomeController` | `ResidentHomePage`, `/resident/home-summary` | COMPLETE (source) | Verify data parity for every resident context and empty/error states. |
| Wallet and transactions â€” `ResidentWalletController`, `WalletController` | `WalletPage`, mobile wallet/deposit endpoints | PARTIAL / VERIFY | Compare balance, ledger ordering, filters, receipt access, and adjustment visibility against web. |
| Deposit creation and receipt â€” wallet endpoints | `WalletPage`, receipt upload and OCR endpoints | COMPLETE (source) | Test image types/size, OCR failure fallback, attachment persistence, duplicate submission, and pending-review status. OCR suggestions must never approve a payment. |
| Invoices â€” `InvoiceController` | `InvoicePage`, invoice QR and WhatsApp endpoints | COMPLETE (source) | Verify invoice PDF/download, signed QR verification, month boundaries, missing invoice, and resident ownership checks. |
| Maintenance â€” `ResidentMaintenanceController`, `MaintenanceController` | `MaintenancePage`, maintenance endpoints | PARTIAL / VERIFY | Exercise create, list, status changes, attachments, cancellation, and invalid transitions against web rules. |
| Polls â€” `ResidentPollsController`, `PollsController` | `PollsPage`, poll/vote endpoints | PARTIAL / VERIFY | Verify resident eligibility, one-vote rules, closed polls, edits/deletes by admins, and result visibility. |
| Notifications â€” `NotificationsController` | `NotificationsPage`, notification list/read/read-all endpoints | COMPLETE (source) | Verify unread counts, paging, read timestamps, and isolation by account/context. |
| Announcements â€” announcements endpoints | `AnnouncementsPage` | PARTIAL / VERIFY | Compare publishing, audience targeting, expiry, and resident visibility. |
| QR resident access â€” `QrController`, `QrAccessController` | `QrPage`, access-link and apartment QR endpoints | COMPLETE (source) | Verify token expiry, replay prevention, revocation, and apartment ownership. |
| Phone correction â€” phone correction workflows | `PhoneCorrectionsPage`, resident request/admin review endpoints | PARTIAL / VERIFY | Test request, approval, rejection, audit, and account identity propagation. |
| Profile / own settings / PIN | `SettingsPage`, `ChangePinPage`, own settings endpoints | PARTIAL / VERIFY | Compare every supported web profile/settings operation. Direct resident PIN change is not a parity gap if the web controller itself intentionally disables it; verify the supported reset route instead. |
| Presence | `PresencePage` and QR/presence APIs | PARTIAL / VERIFY | Confirm resident-facing presence behavior and whether all web actions are intentionally admin-only. |

## 4. Admin functional matrix

| Web capability / controller area | Mobile surface / API evidence | Status | Required proof / remaining work |
|---|---|---|---|
| Building dashboard â€” `AdminHomeController` | `HomePage` / role-aware home | PARTIAL / VERIFY | Compare all dashboard metrics, shortcuts, and empty/error states. |
| Floors and apartments â€” `AdminAptsController`, `BuildingsController` | `BuildingManagementPage`, building-management endpoints | COMPLETE (source) | Verify create/edit/delete/restore, fees, owner data, closed/disabled states, and all building-boundary checks. |
| Resident lifecycle â€” `AdminResidentsController` | `ResidentsPage`, resident list/create/update/move/status/delete endpoints | COMPLETE (source) | Test create, edit, move, activate/deactivate, delete, audit, and resident identity/account side effects. |
| Admin account management â€” `AdminsController`, `AccountManagementController` | `AdminsPage`, `AccountsPage`; some SuperAdmin-specific admin endpoints | PARTIAL / VERIFY | Explicitly compare Admin-scoped actions with web: create/edit/activate/deactivate/reset credentials/permissions/delete. SuperAdmin admin-management endpoints do not prove Admin parity. |
| Finance â€” `ExpensesController`, `RevenuesController`, `CategoriesController`, `FinancialPeriodsController`, `WalletController` | `FinancePage`, `FinancialPeriodsPage`, `WalletPage` | PARTIAL / VERIFY | Verify complete CRUD, validation, period close/reopen, ledger postings, reconciliation, exports, and no cross-building access. |
| Reports â€” `ReportsController` | `ReportsPage` | PARTIAL / VERIFY | Compare report types, totals, filters, date boundaries, export formats, and source data. |
| WhatsApp â€” `WhatsAppController` | `WhatsAppPage`, templates/generate/invoice draft endpoints | COMPLETE (source) | Verify template CRUD permissions, placeholder rendering, phone normalization, draft-only semantics, and tenant/building scope. |
| Cameras / DVR â€” `CamerasController`, `DvrsController` | `CamerasPage`, `DvrsPage`, `LiveCamerasPage` | PARTIAL / VERIFY | Verify DVR CRUD, camera CRUD, stream authorization, MediaMTX cleanup, and failure recovery. Delete DVR endpoint soft-deactivates and attempts stream-path cleanup; test partial cleanup failures. |
| QR access â€” `QrAccessController`, `QrController` | `QrAccessPage`, apartment quick/recovery/welcome QR endpoints | COMPLETE (source) | Test TTL, use limits, revocation, no-store/no-referrer, audit, and building isolation. |
| Polls â€” `PollsController` | `PollsPage` | PARTIAL / VERIFY | Verify admin lifecycle and resident vote permissions. |
| Maintenance â€” `MaintenanceController` | `MaintenancePage` | PARTIAL / VERIFY | Verify admin assignment/status, vendor/cost, expense posting, and all invalid/error states. |
| Announcements â€” announcement endpoints | `AnnouncementsPage` | PARTIAL / VERIFY | Verify target audiences, create/edit/publish/delete, and building scoping. |
| Notifications â€” `NotificationsController` | `NotificationsPage` | PARTIAL / VERIFY | Confirm admin publish/broadcast actions and delivery/read behavior. |
| Permissions â€” `PermissionsController` | `PermissionsPage`, platform permission endpoints | PARTIAL / VERIFY | Verify the Admin's permitted scope, permission catalog parity, templates, deny-by-default, and server-side enforcement. |
| Settings / MFA â€” `SettingsController` | `SettingsPage`, own/building/global/MFA endpoints | PARTIAL / VERIFY | Confirm role-specific setting visibility and write permissions. Admin MFA must remain optional, not forced. |
| Language â€” `LanguageController`, `LanguageManagementController` | `LanguagesPage` | PARTIAL / VERIFY | Confirm whether tenant Admin language actions are present or intentionally SuperAdmin-only; test all four required locales. |
| Audit logs â€” `AuditLogController` | `AuditLogPage` | PARTIAL / VERIFY | Verify admin scope, filtering, and that sensitive fields are redacted. |
| Help / presence / identity / phone correction | `HelpPage`, `PresencePage`, `IdentityPage`, `PhoneCorrectionsPage` | PARTIAL / VERIFY | Compare role-specific actions and ensure identity/security-sensitive actions are constrained. |

## 5. SuperAdmin / SaaS platform matrix

| Web capability / controller area | Mobile surface / API evidence | Status | Required proof / remaining work |
|---|---|---|---|
| SaaS platform dashboard â€” `SaasPlatformController`, `SuperAdminHomeController` | `PlatformPage` | PARTIAL / VERIFY | Compare all metrics, navigation, and platform-level actions. |
| Tenants / companies â€” tenant and platform endpoints | `PlatformPage`, tenant billing and platform APIs | PARTIAL / VERIFY | Test provisioning, suspend/reactivate, tenant ownership, plan entitlement, and isolation. |
| Buildings â€” `BuildingsController` | `PlatformBuildingsPage`, `PlatformBuildingDetailsPage` | COMPLETE (source) | Verify create/edit/status/assignment and tenant/building boundaries. |
| Plans and subscriptions â€” `TenantBillingController` and plan endpoints | `PlansPage`, `TenantBillingPage` | COMPLETE (source) | Verify plan changes, trial end-date extension, entitlement enforcement, billing cycles, and all status transitions. |
| Payments â€” tenant billing/payment endpoints | `PaymentsPage`, `TenantBillingPage` | PARTIAL / VERIFY | Verify submit/review/approve/reject, evidence files, idempotency, and audit. |
| SuperAdmin accounts/admins â€” account/admin endpoints | `AccountsPage`, `AdminsPage` | COMPLETE (source) | Verify status, create/edit, linking existing resident account, PIN/reset flows, permissions, and deletion safeguards. |
| Platform permissions â€” `PermissionsController` | `PermissionsPage`, platform permission endpoints | PARTIAL / VERIFY | Test all permission templates and server-side enforcement, not only UI visibility. |
| Backups â€” `BackupController` | `BackupsPage`, backup create/preview/execute/download/delete/schedule endpoints | COMPLETE (source) | Test backup integrity, restore preview, destructive restore approval, schedule execution, storage failures, and audit. |
| Audit â€” `AuditLogController` | `AuditLogPage`, platform audit and CSV export endpoints | COMPLETE (source) | Verify filters, tenant scope, export contents, and redaction. |
| Application logs â€” `ApplicationLogsController` | `ApplicationLogsPage` | PARTIAL / VERIFY | Verify access controls, filters, pagination, and sensitive-data masking. |
| System health â€” `SystemHealthController` | `SystemHealthPage` | PARTIAL / VERIFY | Compare probes and ensure no secret/config disclosure. |
| Language management â€” `LanguageManagementController` | `LanguagesPage`, language/translation import/export/scan endpoints | COMPLETE (source) | Test upload validation, preview/confirm, rollback/error paths, and Arabic/English/French/German completeness. |
| Identity governance â€” `IdentityGovernanceController` | `IdentityPage` | PARTIAL / VERIFY | Verify all identity governance actions and high-risk confirmation/audit. |
| Account lookup / provisioning â€” `AccountLookupController`, `ResidentAccountProvisioningController` | `AccountsPage`, `ProvisioningPage` | PARTIAL / VERIFY | Compare lookup, link, provision, conflict, and rollback behavior. |
| Demo requests â€” `DemoRequestController` | `DemosPage` | PARTIAL / VERIFY | Confirm list/review/status and any web-only operations. |
| Impersonation â€” `ImpersonationController` | No mobile equivalent by design | INTENTIONAL WEB-ONLY | Preserve the protected sequence SuperAdmin â†’ Admin â†’ Resident â†’ Admin â†’ SuperAdmin. Do not change without dedicated full round-trip tests and explicit approval. |
| SEO / public help / public home | `SeoController`, `HomeController`, `HelpController` | INTENTIONAL / NOT A MOBILE PARITY TARGET | Public website/SEO content is web-specific unless a concrete signed-in mobile workflow is identified. |

## 6. Cross-cutting checks

| Concern | Evidence observed | Status | Exit criteria |
|---|---|---|---|
| Authentication and contexts | Mobile login, refresh, logout, MFA verify, and `/me` endpoints exist. | PARTIAL / VERIFY | Test multi-role and multi-apartment accounts, context switching, revoked sessions, stale security stamps, and optional MFA. |
| Building / tenant authorization | Mobile API has authorization metadata and several resource-scoped handlers. | PARTIAL / VERIFY | For every read/write/delete, test own building allowed, other building denied, other tenant denied, and missing/invalid context denied. |
| CRUD and state transitions | 185 mobile route declarations exist. | PARTIAL / VERIFY | Trace every mobile page action to endpoint, service, persistence, audit, and refresh state; test success and all failure branches. |
| Localization | Web resource files `Shared.ar.resx`, `Shared.en.resx`, `Shared.fr.resx`, `Shared.de.resx` exist. Mobile has `MobileLocalization.cs` and a translation catalog. | NOT PROVEN | Compare every visible mobile string and validation/error message in Arabic, English, French, and German. Web resource existence alone does not prove mobile coverage. |
| UI usability / error handling | Many pages contain catch/alert and reload flows; this is not uniform proof. | PARTIAL / VERIFY | Check loading, empty, offline, unauthorized, validation, conflict, retry, success feedback, and stale-data refresh on each page. |
| Audit / privacy | New QR/WhatsApp/DVR workflows include audit/security handling in source. | PARTIAL / VERIFY | Verify audit rows and ensure secrets, QR links, raw OCR text, and private resident details are not leaked. |
| Android / iOS | Android build has been reported successful previously. Windows host cannot establish an iOS device build. | PARTIAL / VERIFY | Run Android UI smoke tests and a signed/distribution-appropriate iOS build on macOS; unsigned IPA is not install-ready. |

## 7. Test execution evidence

### Completed in this review
- `Tests/BuildingManagement.Mobile.Tests/BuildingManagement.Mobile.Tests.csproj`: **65 passed, 0 failed, 0 skipped** (net10.0).
- The test project built and ran on the connected Windows device using the installed .NET SDK 11.0.101 with the repository's `global.json` roll-forward configuration.

### Not completed / blocked
- The main `BuildingManagement.Tests` run had not produced a final summary at the time this document was written. It remained running after the mobile test project completed.
- A second overlapping test invocation hit a file-lock conflict on `BuildingManagementMVC.dll` held by testhost; that invocation exited with code 1. This is a test-run concurrency/build-output collision, not evidence of an application defect.
- SQL Server-backed integration tests and full database isolation coverage are not certified by the 65 mobile unit/contract tests.
- No Android/iOS UI automation was run as part of this audit.
- No test result should be inferred from test source-file counts.

## 8. Known intentional exceptions and technical debt

1. **Impersonation** remains web-only. Preserve the complete nested return flow: SuperAdmin â†’ Admin â†’ Resident â†’ Admin â†’ SuperAdmin.
2. **Resident identity migration** remains a controlled web/data-maintenance operation; it is not a routine mobile action.
3. **Direct resident PIN change** is not a mobile gap if the web controller intentionally disables that direct operation. The supported account reset/provisioning workflow must be compared instead.
4. **Legacy apartment lifecycle finance recalculation** remains a data-integrity/architecture concern. Do not refactor as part of UI parity without dedicated ledger and regression tests.
5. **iOS signing and distribution** are separate from feature parity; a successful unsigned IPA build does not make the app install-ready.

## 9. Prioritized closure backlog

| Priority | Work item | Acceptance criteria |
|---|---|---|
| P0 | Admin-scoped admin/account management comparison | Every Admin web action is mapped to mobile or explicitly declared web-only; permission and building scope tested. |
| P0 | Tenant/building isolation matrix | Positive and negative integration tests for every resource mutation and sensitive read. |
| P0 | Finance parity | Match ledger, periods, receipts, reconciliation, and report totals; verify no duplicate posting on retries. |
| P1 | Full action-by-action controller trace | Each MVC action is listed with its mobile page, API endpoint, service, persistence effect, and status. |
| P1 | Four-language audit | No missing visible strings or unlocalized errors in ar/en/fr/de. |
| P1 | Error and state-transition audit | Every create/update/delete/approve/reject/restore path has success, validation, unauthorized, not-found, conflict, and network-failure behavior. |
| P1 | Resident maintenance/polls/phone correction | End-to-end lifecycle and permission tests against web behavior. |
| P1 | Backup/restore and language import/export | Integration tests for destructive and failure cases. |
| P2 | Android and iOS UI smoke tests | Sign-in, context selection, role navigation, core CRUD, offline/error handling, and localization on devices. |

## 10. Review limitations and safe next step

This matrix is a **source-backed audit baseline**, not a declaration of complete parity. It identifies the controller/page/API inventory and records what is and is not proven. The next engineering pass should close P0 items first, add or extend integration tests, then update each row from PARTIAL/NOT PROVEN to COMPLETE only when there is direct evidence.

No production database, deployed application, user data, impersonation logic, Git history, or deployment configuration was changed. A focused mobile localization correction batch was applied afterward; details and verification status are recorded in the follow-up addendum below.

## 11. Follow-up work completed on 2026-12-29

### Mobile localization corrections
- Added 63 previously unmapped Arabic static Text values found across MAUI XAML pages to MobileTranslationCatalog, with English, French, and German values.
- The scan found 188 distinct Arabic Text literals before the permissions-action addition; the follow-up scan includes the new label and remains at **0 unmapped literals**.
- Corrected a malformed mixed-language verification placeholder in FinancialPeriodsPage.xaml to a readable Arabic phrase: "ظˆطھط­ظ‚ظ‚ ط¥ط¶ط§ظپظٹ ظ…ظ† ط§ظ„ط®ط§ط¯ظ…".
- Added a regression test to BuildingManagement.Mobile.Tests/MobileTranslationCatalogTests.cs that scans MAUI page XAML and fails if any Arabic static Text literal has no catalog entry.
- git diff --check passed after the localization changes. The XAML coverage regression test is included in the fresh 66/66 passing mobile test run.

### Web shared-resource comparison
- Shared.ar.resx: 2,316 keys; no blank values.
- Shared.fr.resx: 2,316 keys; no blank values; 4 values exactly match Arabic.
- Shared.de.resx: 2,316 keys; no blank values; 3 values exactly match Arabic.
- Shared.en.resx: 1,724 culture-specific keys; no blank values. The neutral Shared.resx contains all 2,316 keys and supplies English fallback values for the 592 keys absent from Shared.en.resx.
- Compared with the Arabic resource, only 2 of those 592 neutral fallback values are Arabic: the language-selector labels for Arabic ("ًں‡ھًں‡¬ ط§ظ„ط¹ط±ط¨ظٹط©" and "ط§ظ„ط¹ط±ط¨ظٹط©"), which are intentionally displayed in their own language. No missing or blank English fallback was found in this comparison.
- The resource-file key-count difference is therefore not a 592-string English defect. Full runtime localization still requires page/error-path verification.

### Current verification
- Fresh mobile test execution after the localization changes and new XAML coverage regression test: **66 passed, 0 failed, 0 skipped** (net10.0).
- Android MAUI build after the localization changes: **succeeded, 0 warnings, 0 errors** (`net10.0-android`).
- Fresh full BuildingManagement.Tests run: **3,435 passed, 0 failed, 0 skipped** (net10.0; completed in 9m 2s).
- Mobile API project build: **succeeded, 0 warnings, 0 errors**.
- No production deployment, database migration, commit, or push was performed.

## 12. Follow-up security and role-navigation pass

### Mobile API authentication sweep
- Added a regression assertion over every registered `/api/v1/mobile/*` route in `MobileApiAuthorizationMetadataTests`.
- The test requires `MobileBearer` on every route except the explicit bootstrap/health/logout routes and `/media/stream`, whose handler validates a separate short-lived signed camera token.
- The first run correctly surfaced `/api/v1/mobile/media/stream` as a route without `MobileBearer`. Source inspection confirmed it is not anonymous: it rejects invalid/expired camera tokens before proxying HLS resources. The test allow-list now documents this separate authentication mechanism.
- Focused authorization metadata tests: **2 passed, 0 failed**. Full mobile suite after the change: **66 passed, 0 failed, 0 skipped**.

### Role navigation correction
- The web `AdminsController` is explicitly SuperAdmin-only; the mobile admin-management endpoints and platform account/identity/system endpoints also enforce SuperAdmin or system permissions.
- The MAUI Admin tab set was incorrectly exposing account management, permissions, identity governance, resident provisioning, system health, and application logs to building Admin contexts. Those tabs have been removed from the Admin role navigation; their SuperAdmin routes remain available to SuperAdmin.
- The standalone Permissions tab was opened without an administrator ID, so it could not load a permission profile. It is now opened from the selected administrator row using a new â€œEdit permissionsâ€‌ action that passes the actual admin ID.
- The new action has Arabic/English/French/German catalog entries. The static XAML scan now includes this additional label.
- Android MAUI build after these UI changes: **succeeded, 0 warnings, 0 errors**.

### Remaining validation boundaries
- The new route metadata test proves that the MobileBearer policy is attached where expected; it does not by itself prove every handler's resource-level authorization. Handler-level tenant/building/permission integration tests are still required for each sensitive workflow.
- The admin permission editor is wired to the existing API/client methods and compiles, but an interactive device-level smoke test is still outstanding.
- No database migration, production deployment, commit, or push was performed. The SuperAdmin â†’ Admin â†’ Resident â†’ Admin â†’ SuperAdmin impersonation return flow was not modified.

## 13. Existing financial and isolation test evidence reviewed

The full web test suite includes focused workflow tests that go beyond simple DTO/controller coverage:
- `TargetExpenseRevenueWorkflowServiceTests`: atomic expense posting across ledger/source allocations/audit, reversal entries, rejection of reversals outside the original financial period, and idempotent revenue posting.
- `FinancialIsolationTests`, `SoftDeletedApartmentFinancialGuardTests`, and `TargetDepositWorkflowServiceTests`: financial scope and cross-building safeguards are covered in the web test project.
- `AdminResidentsCoverageS13Tests` and `AdminResidentsWriteCoverageS13Tests`: controller-level building selection and cross-building authorization branches are represented.
- `AuthorizationEvaluatorTests` and `TargetAuthorizationResourceResolverTests`: permission evaluation and resolved resource scopes are covered.

These are meaningful existing protections, and the complete web suite passed 3,435/3,435. They do not replace a route-by-route mobile integration matrix: some tests exercise shared services or MVC controllers rather than the mobile HTTP endpoint and actual MAUI interaction. The remaining parity audit will distinguish shared-service proof from end-to-end mobile proof instead of counting them as equivalent.

## 14. Permission editor and permission API hardening

- The permission editor previously rendered raw permission identifiers (for example `expenses.manage`) and assigned every row the placeholder group `geral`. It now displays Arabic descriptions and groups, with catalog translations for English, French and German.
- The API toggle endpoint now rejects blank, oversized, or unknown permission keys; only entries in `AdminPermissions.All` can be granted or revoked. This closes the possibility of writing arbitrary permission strings through the mobile endpoint.
- Translation catalog duplicate keys discovered during this pass were removed (6 duplicate entries); the catalog now has no duplicate keys.
- Rebuilt Android MAUI after these changes: **0 warnings, 0 errors**.
- Re-ran the complete mobile test project: **66 passed, 0 failed, 0 skipped**.
- Rebuilt Mobile API after endpoint hardening: **0 warnings, 0 errors**.

### Scope note
The existing `AccountsPage` already exposes the broader SuperAdmin admin-account lifecycle (create, edit, permissions, status, PIN change, delete) through the `/superadmin/admins` API. `AdminsPage` is the legacy admin-list/permission view. The final parity trace must verify that navigation reaches the intended full lifecycle and must not mistake the legacy list endpoint for the whole account-management feature.

## 15. Finance mobile workflow trace

The Admin Finance screen is not just a read-only dashboard. Source tracing confirms the MAUI `FinancePage` calls the client methods for:
- loading expenses and revenues by selected month;
- posting expenses and revenues with unique command IDs;
- reversing a posted item with a required reason and a unique command ID;
- listing, creating, updating, deactivating/deleting, and reordering building financial categories.

The corresponding mobile API handlers require the `admin` role, a building context, the relevant feature entitlement and fine-grained permission (`expense.read/post/reverse`, `revenue.read/post/reverse`, or `categories.manage`). Posting and reversal call the shared `TargetExpenseRevenueWorkflowService`; the web test suite's ledger tests verify source/allocation/audit consistency, reversal integrity, period boundaries and idempotency. The mobile screen refreshes after successful mutations and reports failures through alerts.

Evidence boundary: these are source-level UIâ†’clientâ†’endpointâ†’shared-service links plus shared-service tests. A live authenticated device-to-database test for every finance mutation remains outstanding; do not label that end-to-end test complete.

### Finance authorization scope confirmation
The shared `MobileRequestAuthorizer.CanAccessAsync` path revalidates the authenticated account ID, security stamp, active role context and tenant context against the current identity store before evaluating a building-scoped authorization resource. `HasFeatureAsync` also revalidates the current context before evaluating tenant entitlement. Thus the Finance endpoint checks are not relying only on a client-supplied building ID or stale JWT claims. This is source-confirmed authorization behavior; cross-tenant HTTP integration cases remain part of the outstanding end-to-end test work.

### Finance endpoint integration coverage discovered
Additional existing SQL Server integration tests were located in `MobileFinanceGuardsIntegrationTests`, `MobileFinanceExpenseCoverageS02Tests`, and `MobileFinanceRevenueCoverageS02Tests`. They exercise real HTTP login/token issuance, Admin reads, resident denial, invalid month/command/reversal validation, posting, reading posted entries, and reversal behavior. Category endpoint behavior is covered by `MobileFinanceCategoriesCoverageS02Tests` using the real endpoint registration on an in-memory TestServer. These tests were part of the previously completed full web test run (3,435 passed); this upgrades finance evidence beyond shared-service-only tests, although it still does not simulate tapping through the MAUI UI on a physical device.

## 16. SuperAdmin account navigation correction

- The primary SuperAdmin navigation tab previously opened the legacy `AdminsPage` (list + activation only), even though the fuller `AccountsPage` already implements the complete managed-admin lifecycle through the dedicated `/api/v1/mobile/superadmin/admins` endpoints.
- The SuperAdmin tab now opens `AccountsPage` directly under a clear â€œAccount managementâ€‌ label. This exposes the already implemented create, edit, permission assignment, activate/deactivate, PIN change and delete actions from the main navigation. The existing `HomePage` platform-accounts shortcut already routed to this same page.
- Existing `MobileManagedAdminsCoverageS08Tests` exercise the HTTP lifecycle, validation, missing-account and non-SuperAdmin/impersonated denial cases. The 3,435-test web suite includes these tests.
- Removed the temporary legacy-page permission button rather than introducing a second, less-tested permission workflow.
- Final verification after the navigation/catalog changes: Android build **0 warnings / 0 errors**; mobile tests **66 passed / 0 failed / 0 skipped**.


## 17. Maintenance, polls, announcements and notification workflow trace

### Maintenance: important functional split
- The MVC MaintenanceController manages the building's maintenance ledger (Index, Add, Update, Delete, AddToExpenses) through TargetMaintenanceService and records audit events. ResidentMaintenanceController.Index reads the resident maintenance log.
- The mobile MaintenancePage and /api/v1/mobile/maintenance endpoints operate primarily on MaintenanceRequests: residents can submit requests; Admins can list, change status, delete eligible requests, and post a request cost to Finance. The UI refreshes after successful mutations and shows error alerts for create/status/post/delete failures.
- Mobile request endpoints enforce current role, building/apartment context, maintenance plan feature, maintenance.manage, and, for expense posting, expenses plus expense.post. The request test suite verifies resident apartment scoping, inactive-apartment rejection, Admin permission/feature denial, status validation/history, attachment and posted-ledger deletion conflicts, successful create/status/delete, and database persistence.
- **Parity result: PARTIAL.** The mobile request workflow is covered, but the MVC maintenance-record CRUD surface (Add, Update, vendor/date/cost/status editing and AddToExpenses against maintenance records) is not represented as the same mobile workflow. Do not equate request CRUD with the web maintenance ledger. This is a P1 functional parity gap pending product decision and a dedicated mobile design/test.

### Polls: workflow and guard evidence
- MVC Admin supports list, create (including deadline), close, reopen and delete; Resident supports active-poll list and vote. The mobile page supports list, create, vote, close/reopen and delete.
- Mobile endpoints require MobileBearer, polls plan entitlement, building context and polls.manage for Admin management; residents must have a current active apartment context. Voting is apartment-scoped and the service rejects closed/unavailable polls and repeat apartment votes.
- MobilePollsLifecycleIntegrationTests exercises a real HTTP login/token flow: Admin creates a poll, Resident sees and votes, a second vote conflicts, a voted poll cannot be deleted, an untouched poll can be deleted, unknown status/delete return not found, and too few options are rejected. Guard tests cover feature and role/permission restrictions.
- **Parity result: PARTIAL.** Core lifecycle is proven at API/database level. The mobile create UI does not expose the web deadline field; the page silently logs failures for close/reopen and delete rather than consistently presenting a user-facing error. The voting error text also contains a wording typo. Add deadline input and visible mutation feedback before marking COMPLETE. Runtime localization of dynamic strings remains unproven.

### Notifications and announcements
- MVC Notifications supports role-specific paged inboxes, single-read and mark-all-read. Admin-only WhatsApp Compose/Publish is a separate targeted-apartment workflow, protected by the WhatsApp feature and integration.whatsapp.send; publishing is blocked during impersonation and writes an audit event that explicitly distinguishes a WhatsApp draft from delivered WhatsApp content.
- Mobile Notifications supports role-specific inboxes, single-read and mark-all-read. Mobile Announcements supports Admin publication to all active apartments and Resident viewing/mark-read. The page refreshes after successful read operations and reports the bulk-read failure; single-read exceptions are currently only written to debug output.
- Mobile notification read/list endpoints check the current context and, for Admin, notification.dispatch, but the inspected handlers do not consistently call HasFeatureAsync(user, notifications, ...); the announcements endpoints do. MVC NotificationsController has a controller-level PlanFeature(notifications). This is a plan-entitlement parity/security validation gap for the generic mobile notification inbox/read endpoints and needs explicit tests and a guard correction.
- The mobile announcement API broadcasts to all active apartments; the MVC NotificationsController.Publish targets one apartment and uses the WhatsApp draft workflow. These are different business actions, not direct one-to-one parity. The mobile AnnouncementsPage currently presents all-building announcement composition, not the MVC targeted WhatsApp compose/publish workflow.
- **Parity result: PARTIAL.** Inbox and read-state workflows exist, and announcement broadcast exists. Targeted WhatsApp composition remains a distinct workflow; notification feature entitlement and visible single-read error feedback need attention. Admin inbox permission behavior should also be compared carefully because the MVC Index action is role/building-scoped while the mobile inbox requires notification.dispatch.

### Localization evidence boundary
- The inspected Maintenance, Polls, Announcements and Notifications code-behind still contains dynamic Arabic-only prompt text, status labels, summaries, and some error messages. MobileTextLocalizer.Apply(this) covers XAML text, but it does not automatically translate arbitrary strings assigned in code-behind. These screens therefore cannot yet be certified in English/French/German based only on the static XAML catalog scan.
- Add a runtime localization test or a code-behind string audit for these screens; avoid claiming all four languages are complete until dynamic text and API validation/error messages are covered.

## 18. Next audit priorities
- P1: Add plan-feature checks to the mobile generic notification inbox/read endpoints and tests for disabled notifications entitlement; reconcile Admin inbox permission behavior with MVC.
- P1: Decide whether mobile needs parity for MVC maintenance ledger CRUD in addition to resident maintenance requests; implement only after preserving financial posting invariants and adding integration tests.
- P1: Add poll deadline entry and visible error handling; add tests for deadline behavior and status transition UI.
- P1: Complete four-language runtime review of Maintenance, Polls, Announcements and Notifications dynamic strings.
- P1: Trace resident phone correction, resident provisioning/PIN reset, and apartment assignment end-to-end against MVC controller actions.
- P2: Compare targeted WhatsApp compose/publish and other notification channels separately from all-building announcements.

These findings are source-traced and backed by the named existing tests where stated. They do not constitute physical-device UI automation or a complete action-by-action audit of all 48 MVC controllers.


## 19. Corrective fixes from the continued audit

### Generic notifications authorization parity
- Corrected the mobile generic notification inbox, single-read and read-all handlers to enforce the same notifications plan entitlement as MVC NotificationsController.
- Admin inbox access now validates the current Admin context without requiring notification.dispatch, matching MVC NotificationsController.Index/MarkRead/MarkAllRead. The dispatch permission remains required for announcement/WhatsApp publication.
- Added regression coverage for disabled notifications entitlement and for Admin inbox/read access without the publication permission.
- Focused mobile notification tests after these changes: **19 passed, 0 failed, 0 skipped**.

### Resident provisioning batch size and impersonation
- The ProvisioningPage accepted a batch size and MobileApiClient sent it in the JSON body, but the API handler previously ignored that body and always provisioned 25 accounts. Added MobileProvisioningBatchRequest and wired request.BatchSize into ResidentAccountProvisioningService.ProvisionBatchAsync; the service enforces its configured 1..MaximumBatchSize bound.
- Added an explicit non-impersonated SuperAdmin guard to both mobile provisioning report and batch endpoints, matching ResidentAccountProvisioningController's restriction.
- These last provisioning changes are source-reviewed but still require a focused endpoint integration test and fresh build/test verification before being considered fully verified.


## 20. Resident management, phone correction and account provisioning trace

### Building-scoped resident management
- MVC AdminResidentsController exposes Index, Details, Create, Edit, Move, ChangePin, Disable, Enable, Delete and a separate SuperAdmin-only legacy migration workflow.
- Mobile ResidentsPage exposes list, create, edit, move, enable/disable and delete. The mapped endpoints require a current non-impersonated Admin context, residents.manage and resident_management entitlement; write endpoints check the target resident belongs to the current building before mutation. Move delegates to ResidentsService.MoveAsync, and delete/status changes use the same service layer.
- The mobile UI refreshes after successful changes and generally presents error alerts for create/edit/move/delete; status-change failures are only logged to Debug. The UI also uses hard-coded Arabic dynamic labels/status summaries, so this page is not yet certified in all four languages.
- **Parity result: PARTIAL/VERIFY.** The principal resident CRUD and move/status actions exist, but verify complete MVC view-field parity and end-to-end cross-building denial for each mutation. SuperAdmin legacy resident migration is not a normal mobile operation and must not be treated as routine parity scope.

### PIN and resident-account lifecycle
- MVC AdminResidentsController.ChangePin explicitly disables direct PIN changes from the resident profile and redirects to verified individual account enrollment. Therefore, the absence of a direct resident PIN reset button in mobile ResidentsPage is not a parity defect by itself.
- SuperAdmin account management exposes managed-account PIN reset with identity verification and no-store response headers. Resident account provisioning is a separate SuperAdmin workflow: MVC ResidentAccountProvisioningController blocks impersonated sessions and creates pending accounts in a controlled batch; the provisioning service revalidates each candidate under a serializable transaction and does not issue a credential during batch provisioning.
- The mobile ProvisioningPage accepted a user-entered batch size and sent it in JSON, but the API handler was hard-coded to 25. This was corrected in this pass by binding MobileProvisioningBatchRequest and forwarding BatchSize to the service, which clamps to its configured maximum. Both mobile provisioning endpoints now explicitly reject impersonated SuperAdmin contexts to match MVC.
- **Verification boundary:** the provisioning batch-size and impersonation corrections still need a focused API integration test. They are not yet counted as test-proven.

### Resident phone correction
- Mobile resident submission requires a current, non-impersonated resident context, exact account/person association, a registered phone, and a bounded requested value; it creates a review-required request and rejects duplicate/pending conflicts.
- Admin review queue is building-scoped and requires resident_management plus residents.manage; SuperAdmin queue/review requires system-level ManageResidents. Both reject impersonated sessions. Review requires a reason and resolves a pending request once.
- Existing MobileResidentPhoneCorrectionsCoverageS08Tests cover invalid role/context, impersonation, stale security stamp, input validation, duplicate pending submission, unavailable registered phone, SuperAdmin queue permission, Admin building-scoped queue, reason validation, unknown requests, and one-time review behavior.
- The mobile page allows Resident submission and Admin/SuperAdmin review. It refreshes the queue after review; submission currently confirms the returned result but does not show a persisted request-status/history view.
- **Parity result: PARTIAL/VERIFY.** The mobile workflow is guarded and test-backed. The full corresponding MVC user journey and four-language runtime text still require comparison; do not claim a complete Webâ†”Mobile match from the API tests alone.

### Apartment assignment and identity governance
- Mobile resident Move is distinct from SuperAdmin identity governance occupancy assignment. The mobile Admin move uses ResidentsService.MoveAsync and restricts the target to the current building. SuperAdmin Identity Governance separately supports person, occupancy, and scoped-role lifecycle through dedicated endpoints and the IdentityPage.
- Keep the old resident-identity migration separate: it is a SuperAdmin one-off maintenance route, not a customer-facing mobile feature. No identity migration was run during this audit.


## 21. SuperAdmin backup, restore and system operations

### Backup and restore
- MVC BackupController plus its partial controllers provide backup inventory/stats, ZIP creation, scheduled settings and run-now, file download/delete, restore preview/execute, Excel template download/import confirmation, and JSON/Excel export.
- Mobile BackupsPage and platform backup endpoints provide inventory/stats, ZIP creation, scheduled settings/run-now, protected file download/delete, restore preview, selected-collection restore with merge/overwrite confirmation. API guards use system-level ViewBackups/CreateBackup/RestoreBackup/DownloadBackup/DeleteBackup permissions rather than relying on UI visibility alone.
- Existing test inventory includes mobile backup read/write coverage, MVC backup action/restore/Excel/export coverage, backup file-protector key rotation, persistence, scheduled backup, and SQL Server backup/restore integration tests.
- **Parity result: PARTIAL.** The core ZIP/schedule/restore lifecycle is represented in mobile. MVC Excel template/import and JSON/Excel export actions are not surfaced in the inspected mobile BackupsPage/API. These are separate P1/P2 parity items depending on whether spreadsheet workflows are required on mobile; do not describe backups as fully identical.

### System health and application logs
- MVC SystemHealthController is available to SuperAdmin and Admin with ViewSystemHealth permission; mobile has a SystemHealthPage and ApplicationLogsPage with dedicated endpoints. The earlier source matrix records these as present, but device-level UI verification and exhaustive response-field/error-path comparisons remain outstanding.

### Controller inventory correction
- The current Controllers directory contains 59 source files when partial controller files are counted separately, and the MAUI Pages directory contains 40 XAML pages. The earlier 48-controller figure in the baseline was an earlier inventory snapshot; the final action-by-action count should use distinct controller classes/actions, not raw partial-file count.


## 22. Superseding notes for earlier interim findings

- Section 12's sentence describing a temporary Edit permissions button on the legacy AdminsPage reflects an intermediate state only. That button was subsequently removed; the final SuperAdmin primary tab opens the complete AccountsPage lifecycle as documented in section 16.
- Section 17's notification feature/permission gap was corrected and regression-tested as documented in section 19. The current implementation enforces the notifications entitlement and aligns Admin inbox/read access with MVC role/building scoping; notification.dispatch remains for publishing.
- Section 17's initial statement that the mobile notification endpoints lacked entitlement checks is historical evidence of the defect found, not the final code state.


## 23. Navigation reachability cross-check

- AppShell deliberately keeps only a small set of role-specific bottom tabs. It is not the complete feature inventory. HomePage builds the role/permission-aware dashboard tiles and routes to Maintenance, Polls, Announcements, Notifications, Finance, Reports, Cameras, Phone Corrections, Building Management, Residents and the SuperAdmin pages.
- In particular, Admin Maintenance/Polls/Announcements/Notifications are reachable through HomePage even though they are not all bottom tabs. Admin Announcements/Polls tiles are permission-gated; Admin Notifications is role-gated and now aligns with the generic inbox authorization correction in section 19.
- Do not classify a page as missing solely because it is absent from the bottom tab bar; the final parity check must include both AppShell tabs and HomePage tiles.


## 24. Verification after this audit continuation

- Mobile generic notifications focused endpoint suite after entitlement/permission corrections: **19 passed, 0 failed, 0 skipped**.
- BuildingManagementMVC project build after notification and provisioning endpoint changes: **succeeded, 0 warnings, 0 errors**.
- Mobile test project after the same changes: **66 passed, 0 failed, 0 skipped**.
- Android MAUI build after the contract/API changes: **succeeded, 0 warnings, 0 errors**.
- git diff --check completed with no whitespace errors. Git emitted only line-ending normalization warnings (LFâ†’CRLF) for already-modified files.
- The earlier complete web test run remains **3,435 passed, 0 failed, 0 skipped**; after the latest notification change, the focused 19-test subset was rerun. The entire 3,435-test suite was not rerun after the final two small API changes.
- Current working branch remains main tracking origin/main. Changes are local and uncommitted; no commit, push, production deployment, database migration, or impersonation source change was made.


## 25. MVC action inventory baseline

A fresh source scan of Controllers found:
- **61 controller source files** (including partial controller files).
- **48 distinct controller class declarations**.
- **253 public MVC action signatures** returning IActionResult/Task<IActionResult>, representing **159 distinct action names**. Overloaded GET/POST actions are counted separately; helper methods and minimal API routes are not part of this MVC count.
- The source set includes the full account/login/MFA/PIN, resident, Admin, SuperAdmin/SaaS, finance, maintenance, polls, notifications, backup/restore/import/export, identity governance, language management, impersonation, QR, cameras/DVR, reporting, health, logs and settings controllers.

This inventory corrects the earlier file/class count ambiguity. The parity matrix has deep action-level traces for the workflows called out in its follow-up sections, but **not all 253 MVC action signatures have yet been individually paired with a mobile UI control, mobile client call, API handler, persistence assertion, authorization test and ar/en/fr/de runtime check**. Any final overall rating must remain PARTIAL until that exhaustive mapping is completed.


## 26. Full web suite reconciliation after notification authorization change

- A fresh full BuildingManagement.Tests run completed with **3,436 passed / 1 failed / 0 skipped / 3,437 total**. The only failure was an obsolete integration assertion in MobileApiIntegrationTests.Admin_mobile_endpoints_are_available: it still expected an Admin without notification.dispatch to be forbidden from reading the Admin inbox.
- This expectation contradicted MVC NotificationsController.Index, which grants the building-scoped inbox to Admin by role/building context and reserves notification.dispatch for Compose/Publish. Updated the integration test to assert the inbox is available and kept global settings/deposit endpoints forbidden.
- Rebuilt and reran that exact SQL Server integration test after the correction: **1 passed, 0 failed**. The complete 3,437-test suite was not rerun after this final assertion update; all other tests passed in the preceding full run.


## 27. Maintenance and polls parity corrections (current continuation)

### Maintenance manual-record lifecycle
- The MVC Admin MaintenanceController supports manual record Add, Update, Delete and AddToExpenses. Before this pass, the mobile page supported resident request creation, Admin status transitions, delete and ledger posting, but did not expose the web's manual Add/Update record actions.
- Added authenticated mobile endpoints `POST /api/v1/mobile/maintenance/records` and `PUT /api/v1/mobile/maintenance/{id}/record`, both constrained to Admin + current building context + `maintenance.manage` + maintenance plan entitlement. They call the existing TargetMaintenanceService AddAsync/UpdateAsync; service validation, building filter and posted-ledger edit guard remain authoritative.
- Added matching MAUI Admin UI actions to create and edit a manual maintenance record (title, description, ISO date, vendor and status). Resident request submission remains a separate resident-only flow. Existing Admin expense posting and guarded deletion are unchanged.
- Added endpoint integration tests for successful create/update persistence, resident denial and invalid date rejection. The focused suite later passed all 26 tests (including poll lifecycle/guards).

### Poll deadline and action feedback
- MVC PollsController.Create accepts an optional deadline; the mobile API already accepted and validated it, but the MAUI form always sent null. The mobile create form now asks for an optional `YYYY-MM-DD` deadline, validates it before submission and displays the deadline on each poll row.
- Admin poll close/reopen and delete exceptions previously went only to Debug output. The mobile UI now shows a user-facing error alert while retaining the existing refresh-on-success behavior.
- Added English/French/German translation entries for new maintenance record and poll deadline labels/errors. The source Arabic remains the fallback language.



## 28. Verification results for sections 27 changes

- Focused maintenance + poll endpoint integration tests: **26 passed, 0 failed, 0 skipped**. This includes new manual maintenance record create/update persistence tests, resident-role denial, invalid-date rejection, plus existing maintenance delete/status and poll lifecycle/guard tests.
- Updated the mobile endpoint authorization metadata test to expect seven maintenance routes (the five existing routes plus the new manual-record POST and PUT routes). This test had initially failed only because its expected route count was stale; after updating the assertion, the complete mobile test project passed: **66 passed, 0 failed, 0 skipped**.
- Android MAUI build: **succeeded, 0 warnings, 0 errors**.
- BuildingManagementMVC web project build: **succeeded, 0 warnings, 0 errors**.
- `git diff --check`: passed. Git only reported its usual LFâ†’CRLF normalization notices for modified files.
- These are focused tests and project builds, not a fresh full 3,400+ web suite or physical-device UI run. The latter remain verification work before release.


## 29. Financial reports action-level parity

- MVC ReportsController exposes Index(range) and ExportCsv(range), guarded by Admin role, reports plan entitlement and ViewReports permission.
- Mobile provides the matching financial JSON and CSV endpoints; the ReportsPage exposes range selection, summary metrics, monthly performance, expense-category totals, wallet distribution, debtors and creditors, and CSV sharing. This pass added wallet distribution to the mobile screen because the API already returned `wallets` but the page did not render that collection. Range choices are now translated through the mobile catalog.
- MobileFinanceReportsCoverageS02Tests exercise default and supported ranges, invalid range rejection, impersonation denial, permission/entitlement enforcement, CSV export/audit, spreadsheet-formula neutralization, and category/debtor/creditor aggregation. The report fixture confirms the wallet collection is returned.
- **Parity result: FUNCTIONAL DATA PARITY, PRESENTATION PARTIAL.** Mobile exposes the same report dataset and CSV workflow, but its native list presentation does not reproduce the web chart visualizations one-for-one. Physical-device readability and all four runtime languages remain to be verified.


## 30. Announcement entitlement correction and inbox feedback

- MVC NotificationsController applies the `notifications` plan feature to all actions, including Publish. The mobile announcement publish handler previously checked Admin role and `notification.dispatch` but omitted the plan entitlement. Added the missing `HasFeatureAsync(user, "notifications")` guard and a regression test proving publication is forbidden when the tenant lacks the notifications feature.
- Resident announcement read failures were only written to Debug output, and a false result from MarkNotificationReadAsync was ignored. The page now displays an error alert when the server rejects the read update or the request fails. Added the corresponding en/fr/de translation.
- Announcement creation fan-out and inbox paging remain covered by existing endpoint tests: Admin publication requires dispatch permission and targets active apartments; resident inbox is apartment-scoped and filters announcement records. Admin generic notification inbox remains a separate page/workflow.


## 31. Announcement and report verification refresh

- Announcement create + inbox focused integration tests after the missing entitlement guard and read-feedback correction: **18 passed, 0 failed, 0 skipped**.
- Financial reports focused integration tests: **11 passed, 0 failed, 0 skipped**.
- Mobile test project after the maintenance, poll, reports and announcement translation changes: **66 passed, 0 failed, 0 skipped**.
- Android MAUI build after the latest changes: **succeeded, 0 warnings, 0 errors**.
- `git diff --check` passed; remaining output consists only of Git LFâ†’CRLF normalization notices.


## 32. Resident account provisioning: API exists, native workflow not found

- MVC `ResidentAccountProvisioningController` exposes a SuperAdmin-only report (`Index`) and controlled batch provisioning (`Provision`). Both explicitly deny impersonated sessions; batch size defaults to 25 and delegates to `ResidentAccountProvisioningService.ProvisionBatchAsync`.
- Mobile API has `GET /api/v1/mobile/provisioning/report` and `POST /api/v1/mobile/provisioning/batch`, both `MobileBearer` protected, SuperAdmin-only, deny impersonation and require the `provisioning` plan feature. They delegate to the same provisioning service, preserving the core business rules.
- Repository-wide source search found no MAUI page, API-client method or native UI reference to either provisioning route. Therefore this is **API/service parity only; mobile UI parity is missing**, not complete. The mobile endpoints also have no dedicated functional integration test file; existing authorization metadata coverage only verifies route authorization presence. Add native SuperAdmin UI plus endpoint tests for role/impersonation/entitlement, batch-size validation, created/skipped/remaining results and repeat/idempotency behavior before claiming parity.
- This controlled resident-account provisioning process is not the same as issuing resident PINs. The service's identity and phone uniqueness safeguards remain authoritative; do not introduce automatic PIN issuance.


## 33. Correction to section 32 â€” resident provisioning UI is present

A deeper repository-wide search found the MAUI `ProvisioningPage`, its API client methods in `MobileApiClient.Sections.cs`, and its SuperAdmin tab registration in `AppShell.cs`. The earlier statement that no native page/client existed was incorrect and is superseded by this correction. The workflow is wired end-to-end at source level: page â†’ client â†’ MobileBearer endpoints â†’ shared `ResidentAccountProvisioningService`.

Existing `ResidentAccountProvisioningServiceTests` cover classification, batch creation, preservation of multiple apartment scopes, pending-only status, and the important invariant that no credential/PIN is created. Remaining verification is endpoint-level authorization/feature/impersonation and request-boundary integration coverage, plus a physical-device UI check.

A UI accuracy issue was found and corrected: the provisioning page had labeled report-wide `TotalAccounts` and `NonActiveAccounts` as batch `Created` and `Skipped`, which was misleading. The labels and backing control names now say â€œtotal accountsâ€‌ and â€œnon-active accountsâ€‌. Both two-pair metric grids now declare four columns to match their four children. This is a reporting/UI correctness fix; provisioning business logic is unchanged.


## 34. Identity governance â€” native coverage present; endpoint authorization tests missing

- The MVC `IdentityGovernanceController` is SuperAdmin-only and applies the class-level `AdminPermission(ManageAdmins)` guard to its inventory, person create/update/archive, pending-account creation, occupancy create/end, and role grant/revoke actions.
- MAUI `IdentityPage` and mobile API cover the same core workflows, and the API checks current context, the `identity-governance` feature, SuperAdmin role, and rejects impersonated sessions on each route. Shared `IdentityGovernanceServiceTests` cover inventory/search, person updates, archive dependencies, occupancy end validation, scoped role grants, and role revocation.
- No dedicated mobile HTTP integration tests were found for the `/api/v1/mobile/identity*` routes; the only matching mobile test was a DTO construction contract test. This leaves route-level denial behavior, entitlement checks, malformed identifiers, and request-to-service persistence insufficiently demonstrated.
- Authorization parity requires a closer check: the MVC controller's class-level `ManageAdmins` permission is explicit, while the inspected mobile identity handlers visibly enforce SuperAdmin + current context + feature but do not visibly call `CanAccessSystemAsync(..., ManageAdmins, ...)`. Confirm whether the current mobile identity authorization policy intentionally grants this to every SuperAdmin; if not, align it with MVC before certification. Do not weaken MVC authorization.


## 35. Identity governance authorization alignment

The source comparison confirmed that MVC `IdentityGovernanceController` requires `AdminPermission(ManageAdmins)` at controller scope. All nine mobile identity routes had checked SuperAdmin role, non-impersonated state, current context and feature entitlement, but had omitted the equivalent explicit `ManageAdmins` system permission check. Added `CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)` to all nine handlers. This aligns mobile with the MVC authorization boundary; it does not broaden access. Endpoint-level denial tests are still needed to lock the parity down.

## 36. Provisioning UI wording and localization

Clarified that the batch operation creates **pending accounts**, not active accounts and not PIN credentials. Updated the SuperAdmin tab, page headings, remaining-count label, button, progress/error wording, and English/French/German catalog entries. The service still creates pending status 0 accounts, marks PIN change required, creates no credential, and preserves each active apartment scope. Service regression tests previously passed; the mobile translation coverage test initially caught the two new labels, which were added to the catalog before the next test run.


## 37. Phone correction workflow â€” source and HTTP coverage present

- MVC exposes anonymous resident request submission and an authenticated Admin/SuperAdmin review queue. The mobile app exposes the resident request and review workflows through `PhoneCorrectionsPage`, reachable from the Home dashboard; it is not a primary bottom tab.
- Mobile resident submission derives the previous phone and building/apartment scope from the authenticated resident context rather than trusting client-supplied identity/scope. It is non-impersonated, current-context validated and rate-limited. Admin review is building-scoped and permission/entitlement checked; SuperAdmin requires the system-level resident-management permission. Review requires a reason and is one-time.
- `MobileResidentPhoneCorrectionsCoverageS08Tests` covers non-resident/impersonated/stale-context denial, requested-phone validation, duplicate pending submission, missing registered phone, SuperAdmin permission denial, Admin queue scoping, review reason/state validation and repeat review conflict. This is a relatively strong mobile parity area at endpoint level.
- Physical-device presentation, translations, and successful approval end-to-end against a real tenant database still require final runtime validation.

## 38. Settings and optional MFA â€” broad source parity

- MAUI Settings supports own profile/preferences, notification preferences, resident apartment label, Admin building settings, SuperAdmin building selection/global settings, and optional MFA enrollment/disable flows. API routes use `MobileBearer`; own settings revalidate current context; building/global changes use matching system or building permissions.
- Admin/building-admin MFA is optional and surfaced only when `CanManageTwoFactor` allows it; it is not forced for administrators. MFA setup/enable/disable/verify have focused integration coverage in `MobileMfaSettingsCoverageS06Tests` and `MobileMfaSettingsIntegrationTests`.
- Remaining verification is UI-level behavior across each role and culture, especially SuperAdmin own-profile contact edits and the role-specific PIN/MFA affordances. Do not change optional MFA policy without a demonstrated regression.


## 39. Platform operations, logs and health â€” native routes and pages verified

- MVC `SystemHealthController.Index` is available to SuperAdmin/Admin with `ViewSystemHealth`; the mobile `GET /api/v1/mobile/system/health` route calls the registered health checks and returns status, version, uptime, database status and last-check time. `SystemHealthPage` consumes this client method and renders those values. Source-level route â†’ client â†’ page wiring is present.
- MVC `ApplicationLogsController.Index` and `ExportCsv` are available to SuperAdmin/Admin with `ViewApplicationLogs`. Mobile `GET /api/v1/mobile/logs` is protected by `MobileBearer` and `system.logs.view`, applies bounded paging and sanitized query filters; `ApplicationLogsPage` provides paging, level and text search. The native page currently does not expose the full web filter set (date range, correlation ID, source/component, exception presence, HTTP status and duration), nor CSV export. **Result: core read/search parity, advanced filters/export partial.**
- Both mobile pages are present and call their corresponding client methods; the API routes are registered in `MobileApiRegistration.Operations1.cs`. These are source-verified, not physical-device verified.

## 40. Backup and tenant billing / SaaS operations â€” broad source coverage

- MVC `BackupController` exposes inventory, create, scheduled settings, run-now, download and delete, with restore functionality implemented through the backup service and related controller partials. The MAUI `BackupsPage` is wired to the platform backup API and exposes inventory, create/share, scheduled configuration, run-now, download/delete, restore preview and confirmed restore execution. Mobile API handlers enforce SuperAdmin, reject impersonation, and check the matching backup permission. This is broad source-level workflow parity; destructive restore still requires dedicated HTTP authorization/restore-session tests and a controlled non-production end-to-end test before certification.
- MVC `TenantBillingController` exposes tenant subscription summary/history, payment submission with proof, replacement subscription start and tenant-scoped proof download. MAUI `TenantBillingPage` and `MobileApiClient.TenantBilling.cs` implement the corresponding summary, proof upload, replacement subscription and proof download workflows. The server derives payment amount/currency from the selected plan and keeps subscription state unchanged until platform approval. This is broad source parity; role/tenant isolation and payment proof integration evidence must be assessed in the dedicated test pass.
- SuperAdmin SaaS pages for plans and payments are present (`PlansPage`, `PaymentsPage`) with client methods and platform routes for plan listing/creation/toggle, payment queue/review/proof, tenant subscription extension/status, demo request review, tenant provisioning and overview/subscriptions. The corresponding public `DemoRequestController` remains a web-facing anonymous lead-capture form; the mobile app covers the SuperAdmin review queue, not a public unauthenticated mobile form. Treat that as channel difference, not missing authenticated mobile admin workflow.

## 41. Audit-log role-scope mismatch â€” confirmed mobile parity gap

- MVC `AuditLogController` explicitly supports three role scopes: SuperAdmin across the platform, Admin within the current building (with `ViewAuditLogBuilding`), and Resident within their own apartment/account (with `ViewAuditLogOwn`). Both page and CSV export apply those scope rules.
- The mobile `GET /api/v1/mobile/superadmin/audit` and CSV route currently require the `superadmin` role and `audit.view.all`; `AuditLogPage` also returns an explanatory message for every non-SuperAdmin profile. Thus Admin and Resident users cannot access the audit views that MVC authorizes for them. The existing mobile implementation is **SuperAdmin-only parity**, not full role parity.
- Recommended correction: add separately scoped Admin and Resident mobile query paths (or safely extend the existing route) that derive building/apartment/user scope from the validated token context, enforce `ViewAuditLogBuilding` / `ViewAuditLogOwn`, and never accept broader client-supplied scope for those roles. Add HTTP integration tests for own-scope success, cross-building/apartment denial, missing permission, stale context and CSV parity before exposing the native page to those roles. Do not weaken SuperAdmin audit restrictions or permit impersonated audit access.


## 42. Resident management lifecycle â€” Admin source parity with one UI feedback defect

- MVC `AdminResidentsController` exposes building-scoped list/details/create/edit/move/enable/disable/delete for Admin and SuperAdmin. The MAUI `ResidentsPage` and `/api/v1/mobile/admin/residents*` routes cover Admin list/create/edit/move/status/delete, with current-context, building ownership, `ManageResidents` permission and resident-management entitlement checks. The move route delegates to the existing `ResidentsService.MoveAsync`; status changes reject non-active account states rather than bypassing verified enrollment.
- The native list labels pending accounts as awaiting individual PIN enrollment and explicitly does not offer direct PIN issuance. MVC's legacy `ChangePin` action itself disables direct profile PIN changes and redirects users to verified individual account enrollment, so the absence of a direct mobile PIN-change action is **not** a parity gap.
- MVC allows SuperAdmin to perform resident record CRUD through the selected-building AdminResidents flow. The inspected mobile `ResidentsPage` and its routes are Admin-only; SuperAdmin has separate identity governance and account-management pages, but those are not a proven one-for-one replacement for every resident occupancy edit/move/delete action. Mark SuperAdmin resident-record lifecycle parity **PARTIAL / needs action-by-action trace**, rather than assuming that account management covers it.
- A native feedback defect is visible in `ResidentsPage.OnToggleStatusClicked`: exceptions are only written to Debug and no user-facing error is shown, unlike the other resident mutations. Add a user-facing failure alert and a focused UI/handler regression test in a later correction batch.


## 43. Test-evidence cross-check for the operational workflows

- Existing focused test files include `MobileAuditCoverageS06Tests`, `MobileBackupsReadCoverageS06Tests` and `MobileBackupsWriteCoverageS06Tests`; backup restore, authorization and persistence also have broader service/controller tests. This supports the existence of mobile audit/backup test coverage, but does not erase the role-scope mismatch in section 41.
- MVC/controller/service coverage exists for `TenantBillingController`, payment submission/review, replacement subscriptions, persistence, `ApplicationLogsController`, `SystemHealthController`, and `DemoRequest` security. The current test-file inventory did not reveal dedicated mobile HTTP integration suites for tenant-billing routes, application-log route authorization/filtering, or system-health route authorization. Those mobile route paths therefore remain **source-verified but not adequately endpoint-tested** in this audit.
- Priority test additions: (1) tenant billing owner/billing-manager allowed versus unrelated tenant/member denied, proof size/type validation, duplicate pending payment and tenant-isolated proof download; (2) application logs missing permission/impersonation/stale-context denial plus bounded filter validation; (3) system health role/permission and impersonation denial; (4) Admin/Resident audit scope tests from section 41.


## 44. SaaS plans and tenant administration â€” two confirmed workflow omissions

- `SaasPlatformController.Plans` supports catalog listing, create, immutable-version cloning (`ClonePlan`) and activation/deactivation. MAUI `PlansPage` supports list, create and toggle, and the mobile API has matching list/create/toggle routes. It does not expose the MVC clone-version workflow. Because commercial plans are intentionally immutable, this is not an edit-screen issue: mobile needs a **clone existing plan into a new version** workflow if full parity is required.
- MVC `SaasPlatformController.Tenants.Details` shows one tenant's memberships, assigned buildings, subscription and tenant audit history. The inspected MAUI `PlatformPage` shows platform metrics and a subscription list, while the mobile tenant API supports provision, extend and status. No matching mobile tenant-details route/client/page was found in the inspected route and page inventory. This leaves tenant-level membership/building/audit inspection incomplete on mobile, even though the top-level subscription controls exist.
- Both are SuperAdmin-only workflow gaps. Recommended order: tenant details first (read-only, low risk), then plan clone (create-only, preserve immutable commercial history). Add route authorization and DTO/service integration tests before implementation is certified.


## 45. Latest verification refresh (29 December 2026)

- Full `BuildingManagement.Tests` suite completed successfully: **3,442 passed, 0 failed, 0 skipped** (8m 55s test duration). This run includes the corrected Admin notification-inbox expectation.
- Mobile test project: **66 passed, 0 failed, 0 skipped**. Focused ResidentAccountProvisioningService + IdentityGovernanceService tests: **11 passed, 0 failed, 0 skipped**.
- Android MAUI build: **succeeded, 0 warnings, 0 errors**. Web project build: **succeeded, 0 warnings, 0 errors**.
- `git diff --check` completed without whitespace errors; Git emitted only line-ending normalization notices (LF â†’ CRLF).
- These results verify builds and automated tests, not iOS signing, physical Android/iOS UI flows, production deployment, or a live production database migration.
