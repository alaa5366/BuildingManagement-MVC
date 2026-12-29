# Mobile / Web Functional Parity Audit
Date: 2026-12-29
Repository: BuildingManagement-MVC
Branch at audit start: main
Starting commit: dc9c852

## Executive result

The mobile app is a substantial implementation, not a dashboard-only shell. The source contains 40 MAUI XAML pages, 48 MVC controllers, and a versioned mobile API mapped into the main MVC host. However, source-level comparison confirms several functional differences. Full mobile/web parity is **not established**.

This is a read-only source audit plus a focused mobile test run. It is not a production smoke test, a manual device walkthrough, or proof that every screen behaves correctly against production data. No application code, database, workflow, or production deployment was changed.

## Baseline and verification

- Git: `main` was clean and aligned with `origin/main` at audit start.
- Starting commit: `dc9c852 Prevent iOS release on workflow-only edits`.
- Mobile UI: 40 XAML pages.
- Web MVC: 48 controllers.
- Mobile API: route registrations are split across Auth, Core, Content, Finance, and Platform files and are mapped by `Services/Mobile/MobileApiRegistration.cs`.
- Focused test run: `dotnet test Tests/BuildingManagement.Mobile.Tests/BuildingManagement.Mobile.Tests.csproj --no-restore --verbosity minimal`.
- Result: **61 passed, 0 failed, 0 skipped** (.NET 10).

The mobile test result verifies the mobile test project only. It must not be represented as proof that all web workflows have mobile equivalents.

## Role-level coverage matrix

| Role / domain | Mobile coverage found | Web comparison | Audit status |
|---|---|---|---|
| Resident home and context | Resident home summary, apartment context, role-aware home | ResidentHomeController and account/context flows | Present; needs end-to-end device verification |
| Resident wallet and deposits | Wallet statement, filters, deposits, receipt upload, pending state | ResidentWalletController and WalletController | Mostly present; receipt-image OCR parsing is missing from mobile |
| Resident invoices | Issue/download invoice PDF | InvoiceController also exposes verification, QR and WhatsApp actions | Partial |
| Resident maintenance | Create/list/update status/delete and expense posting | ResidentMaintenanceController / MaintenanceController | Broad coverage present |
| Resident engagement | Polls, announcements, notifications | ResidentPollsController, PollsController, NotificationsController | Broad coverage present |
| Resident access | QR apartment/access-link flows and phone correction | QrController, QrAccessController, PhoneCorrectionController | Present; verify all edge cases |
| Admin building/apartment operations | Building/apartment/floor management and status changes | AdminAptsController has lifecycle, quick QR, recovery QR, welcome-message operations | Partial; several web operations have no mobile counterpart |
| Admin residents | List/create/update/move/status | AdminResidentsController also has delete and migration operations | Partial |
| Admin finance | Expenses, revenues, categories, periods, reports, deposits | ExpensesController, RevenuesController, WalletController, FinancialPeriodsController, ReportsController | Broad coverage; target finance services are used by finance API |
| Admin accounts/permissions/identity | Admin list/status, permissions, identity governance, provisioning | AdminsController, PermissionsController, IdentityGovernanceController, ResidentAccountProvisioningController | Partial; admin management actions are narrower on mobile |
| Admin communications/media | WhatsApp templates read-only; DVR/camera create/update/live | WhatsAppController and DvrsController have more actions | Partial |
| SuperAdmin platform | Overview, tenants, plans, buildings, accounts, payments, demos, audit, backups, languages | SaasPlatformController, SuperAdminHomeController, account, backup and language controllers | Broad coverage present; not proven complete |
| SuperAdmin impersonation | No mobile impersonation screen/API/client workflow found | ImpersonationController provides enter/exit workflows | Web-only; likely intentional security boundary, confirm product requirement |
| Cross-cutting settings | Own/building/global settings, MFA, language administration | SettingsController and LanguageManagementController | Present; focused authorization metadata tests passed |

## Confirmed functional gaps / differences

### 1. Resident receipt OCR is web-only
- Web: `ResidentWalletController.ParseReceiptImage` accepts a receipt image and runs OCR plus transaction parsing.
- Mobile: wallet supports creating a deposit and uploading a receipt image, but no mobile OCR parsing route or client method was found.
- Impact: residents cannot use the same receipt-reading/auto-fill flow in the mobile app.
- Priority: **P1** if receipt OCR is a required mobile workflow; otherwise document as web-only.

### 2. Apartment admin tools are incomplete on mobile
- Web `AdminAptsController` includes quick-login QR generation, recovery QR issue/cancel, and welcome-message generation, in addition to open/close/disable/enable/edit.
- Mobile building-management APIs/pages cover apartment/floor management and status changes, but no matching mobile flows for those quick QR, recovery QR, or welcome-message actions were found.
- Impact: an admin may need the web app to complete these apartment operations.
- Priority: **P1** for recovery/access workflows; **P2** for welcome-message convenience.

### 3. Resident-management lifecycle differs
- Mobile resident-management endpoints expose list/create/update/move/status.
- Web `AdminResidentsController` additionally exposes delete and legacy migration operations.
- The identity-governance mobile page provides archive/occupancy/role operations, but those are not automatically equivalent to the web delete/migration behavior.
- Impact: some resident lifecycle tasks still require web, or need an explicit product decision that archive replaces delete.
- Priority: **P1** for any required resident offboarding workflow.

### 4. Building admin management is narrower on mobile
- Mobile `AdminsPage` loads admins, opens permission editing, and toggles active status.
- Web `AdminsController` includes create/edit, PIN change, activate/deactivate, and delete.
- SuperAdmin has separate mobile managed-admin create/update/reset-PIN operations; these do not prove parity for the building Admin's own admin-management screen.
- Impact: building-level admin account lifecycle is not fully mirrored.
- Priority: **P1** if building admins are expected to manage other admins from mobile.

### 5. WhatsApp management is read-only on mobile
- Mobile exposes `GET /api/v1/mobile/whatsapp/templates`; the mobile page lists templates only.
- Web `WhatsAppController` supports saving, deleting, and generating WhatsApp messages.
- Impact: the mobile WhatsApp page is an information view, not a full management workflow.
- Priority: **P2** unless mobile message generation is a required daily operation.

### 6. DVR/camera lifecycle is incomplete
- Mobile API supports listing/creating/updating DVRs and adding/updating/deleting cameras.
- The mobile camera page wires create/update and live viewing, but does not wire camera deletion; no mobile DVR-delete endpoint was found.
- Web `DvrsController` supports deleting cameras and DVRs.
- Impact: cleanup/removal tasks require web.
- Priority: **P2**.

### 7. Invoice actions differ
- Mobile invoice page supports invoice retrieval/download.
- Web `InvoiceController` also exposes verification, QR and WhatsApp actions.
- Impact: the mobile app does not expose every invoice-related web action.
- Priority: **P2**; confirm whether those actions should be browser links or native features.

### 8. Impersonation remains web-only
- Web `ImpersonationController` has enter/exit actions.
- No mobile impersonation flow or corresponding client methods were found.
- Mobile API endpoints explicitly reject several sensitive operations when an `impersonated` claim is present.
- Impact: SuperAdmin/Admin impersonation workflows are not available in mobile.
- Priority: **Intentional / decision required**. Do not add or alter impersonation casually. Preserve the verified nested return sequence: SuperAdmin → Admin → Resident → Admin → SuperAdmin.

## Finance and data-source assessment

- The mobile finance endpoints in `MobileApiRegistration.Finance1.cs` use `TargetWalletReadService`, `TargetFinanceReadService`, and `TargetExpenseRevenueWorkflowService`.
- The web Expenses/Revenues controllers also use the Target finance services. This is a positive alignment for core expense/revenue screens.
- The legacy inventory `docs/articles/legacy-paths.md` still records a legacy monthly-finance path in apartment lifecycle processing. In the mobile apartment status endpoint, closing an apartment calls `WalletService.RecalculateDistribution` and `RecalculateRevenueDistribution`. The inventory also identifies the web apartment lifecycle service as a legacy bridge.
- This is an architectural/data-source debt shared with lifecycle processing, not evidence that the normal mobile finance screen itself reads the old aggregates.
- Do not remove the legacy path without owner approval, verified data backup, and reconciliation tests against the canonical ledger.

## Authorization and test assessment

- Mobile API registration uses the named `MobileBearer` JWT policy.
- The mobile test project includes endpoint authorization metadata coverage. It specifically checks the settings endpoints, finance endpoints, categories, financial reports, language administration, permissions, QR, announcements, building management, residents, media, maintenance, polls, and SuperAdmin account/building routes.
- The focused mobile test project passed 61/61 tests on this audit run.
- This does not prove every endpoint's runtime data isolation or every role's exact parity with MVC. The next stage should exercise representative resident/admin/superadmin contexts against seeded integration data, especially tenant/building scoping and mutations.

## Recommended closure order

1. **P1 — Decide and close critical workflow gaps:** resident receipt OCR, apartment recovery QR, admin/resident account lifecycle, and mobile admin-account management.
2. **P2 — Complete operational parity where required:** WhatsApp save/delete/generate, DVR/camera deletion, invoice verification/QR/WhatsApp.
3. **Decision — Confirm intentional web-only scope:** SuperAdmin impersonation and operational migration/maintenance functions.
4. **Data integrity — Keep ledger canonical:** plan and test retirement of the legacy apartment lifecycle recalculation path; do not delete it as part of a UI parity patch.
5. **Verification — Add role-by-role integration scenarios:** resident, building admin, SuperAdmin; assert both allowed and forbidden operations, tenant/building isolation, and mutation results.
6. **Device QA — Walk through each role on Android and iOS:** test online/offline behavior, upload/download, camera streaming, QR, localization/RTL, and navigation.

## Audit boundary

No source-code fixes, schema changes, production actions, release builds, or Git pushes were performed as part of this audit. The audit document is the only intended repository addition. All findings are based on current source and focused test evidence; anything labeled “confirm” needs a product decision or runtime test before being called closed.


---

## Implementation addendum — 2026-12-29

The following code has now been written in the shared MAUI app and Mobile API. This addendum supersedes the earlier statement that the audit report was the only repository addition.

### Implemented in code (not yet built or tested)

- Resident receipt OCR endpoint and MAUI deposit flow: image selection, OCR suggestions for amount/note, manual fallback if OCR is unavailable, and attaching the same receipt after deposit creation.
- Apartment management: quick-login QR generation with configurable expiry/use count; recovery QR issue and revoke; welcome message generation with WhatsApp draft and QR. Temporary credential payloads are marked no-store/no-referrer.
- Resident lifecycle: building-scoped resident deletion through the existing ResidentsService, with role/feature/permission checks and UI confirmation.
- SuperAdmin account management: edit administrator name/phone/active state; link an existing resident account when creating an administrator; assign permissions immediately after creation.
- WhatsApp: built-in and saved templates are listed; create/update/delete saved templates; generate a message draft for an apartment; open WhatsApp for user review; invoice-specific WhatsApp draft action. Save/delete require both the web-equivalent send and configure permissions.
- Media: DVR deletion deactivates the device and attempts to remove associated MediaMTX paths; camera deletion uses the existing mobile camera-delete API.
- Invoices: resident invoice QR share; signed verification QR for issued invoices; invoice WhatsApp draft generation. The InvoicePage no longer constructs an unsigned verification URL.
- New UI text was added to the Arabic/English/French/German mobile translation catalog.

### Deliberately retained as web-only / not treated as missing day-to-day mobile functions

- Nested SuperAdmin impersonation and return-to-account flow. No changes were made to its existing logic; preserve the verified SuperAdmin → Admin → Resident → Admin → SuperAdmin sequence.
- Resident identity migration is a one-off, potentially destructive data-maintenance operation. It remains in the web administration workflow rather than exposing it as a routine mobile action.
- Direct resident PIN change is disabled in the web controller itself; mobile account reset/management remains the supported route.
- Legacy apartment lifecycle finance recalculation is an architectural/data-integrity debt, not a missing screen. It was not refactored in this UI parity batch.

### Verification boundary

- No tests were run after these code changes.
- Build only (no tests): `dotnet build BuildingManagementMVC.csproj --no-restore` succeeded with 0 warnings and 0 errors.\n- Build only (no tests): `dotnet build src/BuildingManagement.Mobile/BuildingManagement.Mobile.csproj --no-restore -f net10.0-android` succeeded with 0 warnings and 0 errors.
- iOS target was not built because the connected development machine is Windows; the shared MAUI code was compiled for Android.
- No database migration, production deployment, APK/IPA release, Git commit, or push was performed.
- The earlier 61/61 mobile test result predates these changes and is not evidence that this implementation batch compiles or passes tests.
- The next verification step is one consolidated build/test pass covering the new endpoints, role scoping, tenant/building isolation, uploads, and all mobile screens before any release.
