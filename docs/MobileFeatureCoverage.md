# Mobile App – Web Feature Coverage Audit

This checklist is the source-of-truth inventory for the single Android/iOS app. It is derived from the current MVC controllers, views, authorization policies, settings models and mobile API. A feature is not complete merely because a navigation item exists: it must use the real API, preserve the existing business rules, enforce permissions and tenant/building/apartment scope, and have tests.

## Cross-role account, identity and settings

- [x] Sign-in for Resident, Building Admin and SuperAdmin; role/context selection for accounts with multiple contexts.
- [x] MFA challenge during sign-in (SuperAdmin mandatory; administrator MFA conditional on account policy).
- [x] Readable account identity; resident is identified by apartment label/number, administrators by real display name; GUID values are filtered.
- [x] SuperAdmin managed-account status and PIN reset; resident identity verification is required and temporary PIN is displayed once.
- [ ] Complete self-service account recovery, quick login, PIN setup/change and resident profile recovery.
- [x] Personal settings API/UI: profile identity/contact fields, language, preferred payment method, notification channels, PIN change and MFA state.
- [x] Optional administrator MFA setup/enable/disable flow with one-time recovery codes; SuperAdmin MFA remains mandatory.
- [x] Building settings API/UI: display name, address, WhatsApp number, invoice day, currency, expense allocation and voting quorum.
- [x] SuperAdmin global settings API/UI: app name, default language, feature flags, session/PIN limits and safe integration-secret rotation (existing secrets are never returned to the client).
- [x] Language administration: enable/disable languages, translation catalogue, source scan, CSV/Excel export and preview-confirmed Excel import, plus runtime refresh.
- [x] Building-admin permission administration with named/described permissions, save, and role templates.
- [x] Resident phone correction request and authorized admin review/approval/rejection workflow.
- [ ] Impersonation / assisted account preview: Admin → resident in own building; SuperAdmin → building admin → resident (nested chain); visible persistent impersonation banner, return-one-level and exit-all controls, original-actor preservation, audited enter/exit events, MFA/permission checks, session revalidation and strict tenant/building/apartment isolation.

## Resident

- [x] Profile/context and personal preferences.
- [x] Notifications and mark-read.
- [x] Wallet summary, deposit submission, receipt upload, deposit history, invoice issue/PDF, and resident statement filters (month/type/status) with pagination.
- [x] Maintenance request submission and maintenance list.
- [x] Poll list and voting.
- [x] Resident home summary: current balance, paid/expected monthly amount, payment progress, lifetime totals, unread count, active polls, open maintenance and recent transactions.
- [ ] Remaining resident dashboard timeline and statement export/download.
- [x] Apartment QR badge download and sharing for the resident's own apartment; QR access is checked against the current tenant feature entitlement.
- [ ] Visitor/access links and QR entry confirmation.
- [ ] Full resident account lifecycle and profile recovery; [x] phone correction request/review.
- [x] Resident announcements read/history with per-announcement mark-read; [ ] notification-channel delivery status.

## Building Admin

- [x] Wallet summary, pending deposits, receipt review, confirm/cancel/reverse workflows.
- [x] Maintenance list/status updates.
- [x] Poll creation, close/reopen and resident voting.
- [x] Building announcements.
- [x] Building settings.
- [ ] Buildings/floors/apartments CRUD and QR recovery/welcome flows.
- [x] Apartment open/close/disable/enable actions from mobile, using the existing building service, financial recalculation on close, notifications and audit events.
- [x] Building administrator mobile inventory: current building, ordered floors, apartment counts, owner/contact, monthly fee and active/closed/disabled state; protected by MobileBearer, live role/tenant validation, resident-management permission and both plan entitlements.
- [x] Resident list/create/edit, move/transfer, and scoped enable/disable for active resident accounts; account status is distinguished from pending PIN enrollment and locked accounts.
- [ ] Verified individual PIN issuance/reset, account recovery and account migration.
- [x] SuperAdmin mobile building-administrator CRUD, activation/deactivation, PIN change, and permission-profile management with MobileBearer + system permission checks and audit-backed service operations.
- [x] Expenses and revenues: scoped list, create and audited reversal workflows in the mobile finance page.
- [x] Finance category create/edit/deactivate/delete and reorder; [ ] allocations, broader invoice browsing/download, and remaining finance workflows.
- [x] Notification list, publish, mark-one-read and mark-all-read; [ ] web-specific compose options and delivery-channel status.
- [x] QR apartment list, badge generation/download, and short-lived one-time or multi-use access-link generation; strict building scope, `residents.manage` permission and `qr_access` plan feature are enforced.
- [ ] QR entry confirmation and visitor lifecycle.
- [x] DVR inventory and configuration: list devices per authorized building, create/update/deactivate DVRs, add/update/remove cameras; credentials remain protected and RTSP sources are restricted by server policy.
- [ ] Cameras live view and authenticated HLS playback in the mobile client.
- [x] Financial reports summary, period selection and CSV export; [ ] audit log.
- [x] Scheduled backup configuration/run, manual backup, backup inventory/download/delete, and restore preview/execute; [ ] Excel/JSON import/export.
- [ ] WhatsApp templates, message generation and delivery workflow.
- [ ] Presence/attendance and service operations.
- [ ] Full permission-based action coverage for every admin permission.

## SuperAdmin / platform operations

- [x] Platform overview KPIs and subscription read list.
- [x] Global settings and building settings selection.
- [x] SuperAdmin building creation/list/details, floor creation, apartment creation and apartment metadata updates.
- [x] Building create/list/details, floor/apartment creation and apartment metadata updates; [ ] tenant onboarding/status, building deletion, member management and member roles.
- [ ] Plans CRUD/clone/enable-disable, pricing and feature configuration.
- [ ] Trial duration/end-date controls and subscription extension/change.
- [ ] Subscription payments, proof download and payment review.
- [x] SuperAdmin demo request inbox, paged contact details, and audited status updates (new/contacted/qualified/closed/spam).
- [x] SuperAdmin account inventory, managed account status and one-time PIN reset with identity-verification confirmation; PIN is returned once over a no-store response.
- [x] Identity governance mobile UI: separate people, account/security inventory, occupancy and scoped-role views; create/update/archive/restore people, create pending accounts, create/end occupancies, and grant/revoke scoped roles. Account status/PIN/credential lifecycle actions remain in the dedicated SuperAdmin accounts module rather than this read-only identity inventory. The API returns readable person/building/apartment labels and selectable active role/building/apartment catalog options. All mutation routes retain SuperAdmin, MobileBearer, context, feature and impersonation checks. Build/runtime verification remains pending.
- [x] Building-admin permission profiles and role templates managed by SuperAdmin; [ ] platform-wide system-role permission governance.
- [x] SuperAdmin mobile language catalogue administration, enable/disable and translation workflows.
- [x] Mobile system health uses registered health checks, database readiness status, assembly version and real process uptime under the system.health.view permission; [x] application logs use the existing sanitized Serilog query service with system.logs.view permission, search/severity filters and server pagination; [x] SuperAdmin audit CSV export uses audit.view.all, no-store headers and formula-safe cells; [ ] full audit filter parity.
- [x] Backup/restore and scheduled backup operations; [ ] remaining operational diagnostics.
- [ ] Platform monitoring and tenant isolation diagnostics.



## MVC controller action inventory (full source audit)

The following source actions were included in the audit. Actions not already marked as mobile-supported above remain in the unchecked backlog; no controller area is intentionally excluded.

### Authentication and account operations
- [x] AccountController: UnifiedLogin, LoginAdmin, LoginResident, LoginSuperAdmin, LoginChoice, SelectRoleContext, ChooseContext, Logout, VerifyTwoFactor (mobile MFA challenge), TwoFactorSetup (mobile setup), EnableTwoFactor (mobile MFA enable), DisableTwoFactor (optional administrator MFA), TwoFactorRecoveryCodes (one-time recovery codes).
- [ ] AccountController: QuickLogin, QuickLoginConfirm, SetPin, ChangePin, GetFloors, GetApartments, CancelTwoFactor (full mobile parity not yet complete).
- [x] AccountManagementController.Index, ResetManagedAccountPin, SetManagedAccountStatus (mobile SuperAdmin account screen uses the same service and one-time no-store PIN response).
- [ ] AccountLookupController.Search; ResetResidentPin and SetResidentStatus as separate endpoints (eligible actions are covered by the managed-account flow).
- [x] Mobile phone-correction request/review APIs cover SubmitRequest, Index and Review; [ ] separate MVC page parity.
- [ ] ResidentAccountProvisioningController.Index, Provision.
- [ ] ImpersonationController.EnterBuildingAdmin, EnterResidentHome, EnterResidentWallet, Exit (existing MVC behavior must be reproduced through secure mobile API endpoints; supports nested SuperAdmin → Admin → Resident and Admin → Resident, with stack-based return).

### Buildings, apartments, residents and administrators
- [x] BuildingsController.Index, Details, AddFloor, AddApartment (mobile SuperAdmin supports building list/details, floor and apartment creation, and apartment metadata update).
- [x] BuildingsController.Create (mobile SuperAdmin creates a building with optional default expense/revenue categories).
- [ ] BuildingsController.Delete, GenerateQuickQr, QrCodes, QrCodesPdf; floor deletion/reordering and apartment deletion are not implemented in the web workflow.
- [x] AdminAptsController.Edit, CloseApartment, OpenApartment, DisableApartment, EnableApartment (mobile supports metadata edit and apartment state actions; contact phone changes remain in resident management).
- [ ] AdminAptsController.Index, GenerateQuickQr, GenerateRecoveryQr, CancelRecoveryQr, GenerateWelcome.
- [x] AdminResidentsController.Index, Create, Edit, Disable, Enable, Move (mobile endpoints use ResidentsService and enforce current building scope).
- [ ] AdminResidentsController.Details, Delete, Migrate, RunMigration, ChangePin (direct PIN changes remain intentionally disabled; use verified individual enrollment).
- [x] AdminsController.Create, Edit, Activate, Deactivate, Delete, ChangePin (mobile SuperAdmin API/UI uses AdminManagementService; legacy MVC index redirects to unified identity inventory).
- [ ] AdminHomeController.Index, ApartmentDetails.
- [x] IdentityGovernanceController.Index, CreatePerson, UpdatePerson, CreatePendingAccount, CreateOccupancy, EndOccupancy, GrantRole, RevokeRole, SetPersonArchived (mobile API and governance UI now cover these workflows).

### Resident and building operations
- [x] ResidentHomeController.Index (mobile home/context summary is partial; complete summary backlog remains).
- [x] ResidentMaintenanceController.Index plus mobile request/list.
- [x] ResidentPollsController.Index, Vote plus mobile vote.
- [x] ResidentWalletController.Index, CreateDeposit, Receipt (mobile supports deposit, receipt upload/download and wallet read).
- [ ] ResidentWalletController.ParseReceiptImage; invoice QR/verification and WhatsApp delivery.
- [x] MaintenanceController.Index, Add, Update, Delete, AddToExpenses (mobile supports request/list/status, guarded delete, and posting maintenance costs to the expense ledger with idempotency, audit, tenant scope and resident notifications).
- [x] PollsController.Index, Create, Close, Reopen, Delete (mobile supports list/create/close/reopen and guarded deletion before voting/lifecycle activity).
- [x] NotificationsController.Index, Publish, MarkRead, MarkAllRead (mobile supports scoped list, publish and mark one/all read; the web-specific Compose options remain).
- [x] Expenses/revenues list and create, audited reversal, and category create/update/deactivate/delete/reorder; [ ] legacy delete parity and allocation workflows.
- [ ] WalletController.Index, AddAdjustment, UpdateDeposit, ConfirmDeposit, CancelDeposit, Receipt (mobile supports read/confirm/cancel/reverse; adjustment/update remain).
- [ ] InvoiceController.Download, Qr, Verify, WhatsApp.
- [x] QrController.ApartmentBadge and GenerateAccessLink (mobile badge and access-link endpoints); [ ] QrController.Index, QrAccessController.Enter, Confirm; QrImageController.Png.
- [ ] CamerasController.Live, GetHlsUrl, Stream.
- [x] DvrsController.Index, Create, Details, Edit, Delete, AddCamera, DeleteCamera (mobile DVR inventory and camera configuration APIs are available).
- [x] ReportsController.Index, ExportCsv (financial report and CSV export are available in the mobile report page); [ ] PresenceController.Heartbeat.

### SaaS and platform administration
- [x] SuperAdminHomeController.Index and SaasPlatformController.Index, Plans, DemoRequests (mobile supports platform overview and subscription read, plus audited tenant provisioning with active-plan, eligible-owner, explicit-building and SuperAdmin-selected trial-end-date choices).
- [x] SaasPlatformController.DemoRequests, UpdateDemoRequestStatus (mobile paged inbox and audited status update).
- [ ] SaasPlatformController.Details, CreatePlan, ClonePlan, TogglePlanStatus, AddMember, UpdateMemberRole, SetMemberStatus, Payments, ReviewPayment, DownloadPaymentProof.
- [ ] TenantBillingController.Index, StartNewSubscription, SubmitPayment, DownloadProof.
- [ ] DemoRequestController.Index, Thanks.
- [x] Mobile platform-admin permission catalogue, per-admin permission updates and role-template application; [ ] web-specific PermissionsController page parity.
- [x] SystemHealthController.Index and ApplicationLogsController.Index (mobile APIs/UI use registered health checks and sanitized logs); [x] AuditLogController.ExportCsv (SuperAdmin-only, formula-safe CSV with no-store headers and mobile share action); [ ] ApplicationLogsController.ExportCsv and AuditLogController.Index.
- [x] SettingsController.Global, Building, Own (mobile settings API/UI added in this batch; remaining platform operational settings not represented by these three models remain under their owning controller).
- [x] BackupController.Index, Create, RunNow, DeleteBackup, DownloadBackup, SaveScheduledSettings, PreviewRestore, ExecuteRestore; [ ] ExportAllJson, ExportJson, ExportExcel, DownloadTemplate, UploadExcel, ConfirmImport.
- [x] LanguageManagementController.Index, SaveLanguage, SaveTranslation, ScanSources, ExportCsv, ImportCsv/Excel preview-confirm; [ ] LanguageController.Set parity.
- [ ] WhatsAppController.Index, Generate, SaveTemplate, DeleteTemplate.
- [ ] HelpController.Index; HomeController.Index, Privacy, AccessDenied, Error, HttpStatusCodePage; SeoController.Robots, Sitemap.


## Architecture and release gates

- [x] One MAUI app targeting Android and iOS from the same codebase.
- [x] Mobile talks to the Backend API only; no direct SQL access from the mobile client.
- [x] Mobile API route implementation has one source of truth in `Services/MobileApiRegistration.cs`; the standalone API host is a thin host that calls the same registration and mapping extensions as the MVC host.
- [x] Settings/MFA endpoints explicitly require the `MobileBearer` JWT policy; signed-JWT acceptance and invalid-token rejection are covered by automated tests.
- [x] Mobile refresh-session and MFA-challenge schema is represented by EF migration `20261127150000_AddMobileApiSessionStorage`; the migration script was generated and inspected without applying it to production.
- [x] Web CSP no longer uses `unsafe-inline` for scripts; rendered inline scripts receive per-response nonces, legacy event handlers are allowed only by response-specific hashes, and `connect-src`/`frame-src` are restricted to same-origin.
- [x] AllowedHosts uses explicit application and local development hosts instead of `*`.
- [x] Signed Android APK workflow is triggered on pushes to `main` and can also be manually dispatched; release signing and public download hash verification are enforced.
- [x] Tesseract language models are restored from pinned upstream commits and SHA-256 verified during build; the large binary models are no longer tracked in Git.
- [x] Independent pages for the API-backed modules currently available: settings, notifications, announcements, maintenance, wallet, polls, finance expenses/revenues, QR access, platform overview and subscriptions.
- [x] Lightweight role-aware home launchpad: loads and validates the current profile only; feature data is fetched when the user opens its independent page to avoid serial dashboard loading.
- [ ] Extend independent pages and navigation to every remaining MVC feature module in the coverage inventory.
- [ ] Complete endpoint parity for every feature listed above.
- [ ] Mobile impersonation API and UI: authorized target discovery, enter/exit stack, persistent banner and audit events; test SuperAdmin → Admin → Resident, Admin → Resident, invalid cross-tenant/building/apartment targets, session expiry/revocation and blocked sensitive actions.
- [ ] Authorization and tenant/building/apartment-isolation tests for all new endpoints.
- [ ] Android emulator end-to-end workflows for all three roles.
- [ ] iOS build/device verification on macOS/Xcode.
- [ ] Final full test/build pass, reviewed diff, then push to main.
- [ ] User-controlled production deployment; no production database changes from this work.

## Identity governance implementation update

- [x] MobileBearer-protected SuperAdmin identity directory API with current-context validation and impersonation rejection.
- [x] Mobile identity screen supports listing/searching people, creating person records, editing person contact details, and archive/restore through the existing audited service.
- [x] Mobile API client handles the identity mutations and retries after a stored-session refresh.
- [x] MobileBearer-protected APIs now expose occupancy creation/end, pending-account creation, and scoped role grant/revoke through the existing audited governance service.
- [x] Mobile UI now surfaces separate account, occupancy and role inventories, with pending-account, occupancy-end, role-grant and role-revoke actions.
- [ ] Automated build, UI, and API authorization tests remain pending for the latest source state. Older GitHub .NET build/test runs are still executing and do not certify the newest commits; this implementation must not be deployed to production yet.
- [x] Android production release workflow is now manual-dispatch only; normal pushes must not trigger a signed production APK upload.

## Current implementation note

The mobile API and UI also include platform language administration (enable/disable, translations, source scan, CSV export and preview-confirmed Excel import), building-admin permission profiles and role templates, resident phone correction request/review, scheduled/manual backup and restore preview/execute, and authorized DVR/camera inventory and configuration. Camera live/HLS playback, visitor entry confirmation, full impersonation, broader SaaS plan/payment administration, and other unchecked items remain explicitly incomplete. The home launchpad remains lightweight; feature data is fetched on demand.
