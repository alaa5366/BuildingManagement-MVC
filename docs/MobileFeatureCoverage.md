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
- [ ] Complete language management: enable/disable languages, translation catalogue, source scan, CSV import/export and runtime refresh.
- [ ] Complete permission administration and role templates.
- [ ] Account phone correction request/review workflow.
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
- [ ] Full resident account lifecycle and profile/phone correction.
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
- [ ] Categories, allocations, invoice browsing/download beyond the resident's monthly invoice, and complete finance workflows.
- [ ] Full notifications compose/publish/mark-all-read.
- [x] QR apartment list, badge generation/download, and short-lived one-time or multi-use access-link generation; strict building scope, `residents.manage` permission and `qr_access` plan feature are enforced.
- [ ] QR entry confirmation and visitor lifecycle.
- [x] DVR inventory and configuration: list devices per authorized building, create/update/deactivate DVRs, add/update/remove cameras; credentials remain protected and RTSP sources are restricted by server policy.
- [ ] Cameras live view and authenticated HLS playback in the mobile client.
- [x] Financial reports summary, period selection and CSV export; [ ] audit log.
- [ ] Backup scheduling, manual backup, download/delete, restore preview/execute, Excel/JSON import/export.
- [ ] WhatsApp templates, message generation and delivery workflow.
- [ ] Presence/attendance and service operations.
- [ ] Full permission-based action coverage for every admin permission.

## SuperAdmin / platform operations

- [x] Platform overview KPIs and subscription read list.
- [x] Global settings and building settings selection.
- [x] SuperAdmin building creation/list/details, floor creation, apartment creation and apartment metadata updates.
- [ ] Tenant onboarding/status, building create/delete, member management and member roles.
- [ ] Plans CRUD/clone/enable-disable, pricing and feature configuration.
- [ ] Trial duration/end-date controls and subscription extension/change.
- [ ] Subscription payments, proof download and payment review.
- [x] SuperAdmin demo request inbox, paged contact details, and audited status updates (new/contacted/qualified/closed/spam).
- [x] SuperAdmin account inventory, managed account status and one-time PIN reset with identity-verification confirmation; PIN is returned once over a no-store response.
- [ ] Identity governance: people, pending accounts, occupancies, role grants/revokes, archive.
- [ ] Platform-wide permissions and role templates.
- [ ] Language catalogue administration.
- [ ] System health, application logs and audit logs.
- [ ] Backup/restore and operational diagnostics.
- [ ] Platform monitoring and tenant isolation diagnostics.



## MVC controller action inventory (full source audit)

The following source actions were included in the audit. Actions not already marked as mobile-supported above remain in the unchecked backlog; no controller area is intentionally excluded.

### Authentication and account operations
- [x] AccountController: UnifiedLogin, LoginAdmin, LoginResident, LoginSuperAdmin, LoginChoice, SelectRoleContext, ChooseContext, Logout, VerifyTwoFactor (mobile MFA challenge), TwoFactorSetup (mobile setup), EnableTwoFactor (mobile MFA enable), DisableTwoFactor (optional administrator MFA), TwoFactorRecoveryCodes (one-time recovery codes).
- [ ] AccountController: QuickLogin, QuickLoginConfirm, SetPin, ChangePin, GetFloors, GetApartments, CancelTwoFactor (full mobile parity not yet complete).
- [x] AccountManagementController.Index, ResetManagedAccountPin, SetManagedAccountStatus (mobile SuperAdmin account screen uses the same service and one-time no-store PIN response).
- [ ] AccountLookupController.Search; ResetResidentPin and SetResidentStatus as separate endpoints (eligible actions are covered by the managed-account flow).
- [ ] PhoneCorrectionController.GetRequestPage, SubmitRequest, Index, Review.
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
- [ ] IdentityGovernanceController.Index, CreatePerson, UpdatePerson, CreatePendingAccount, CreateOccupancy, EndOccupancy, GrantRole, RevokeRole, SetPersonArchived.

### Resident and building operations
- [x] ResidentHomeController.Index (mobile home/context summary is partial; complete summary backlog remains).
- [x] ResidentMaintenanceController.Index plus mobile request/list.
- [x] ResidentPollsController.Index, Vote plus mobile vote.
- [x] ResidentWalletController.Index, CreateDeposit, Receipt (mobile supports deposit, receipt upload/download and wallet read).
- [ ] ResidentWalletController.ParseReceiptImage; invoice QR/verification and WhatsApp delivery.
- [x] MaintenanceController.Index, Add, Update, Delete, AddToExpenses (mobile supports request/list/status, guarded delete, and posting maintenance costs to the expense ledger with idempotency, audit, tenant scope and resident notifications).
- [x] PollsController.Index, Create, Close, Reopen, Delete (mobile supports list/create/close/reopen and guarded deletion before voting/lifecycle activity).
- [x] NotificationsController.Index, Publish, MarkRead, MarkAllRead (mobile supports scoped list, publish and mark one/all read; the web-specific Compose options remain).
- [ ] ExpensesController.Index, Add, Delete; RevenuesController.Index, Add, Delete; CategoriesController.Index, Manage, Add, Update, Delete, Reorder.
- [ ] WalletController.Index, AddAdjustment, UpdateDeposit, ConfirmDeposit, CancelDeposit, Receipt (mobile supports read/confirm/cancel/reverse; adjustment/update remain).
- [ ] InvoiceController.Download, Qr, Verify, WhatsApp.
- [x] QrController.ApartmentBadge and GenerateAccessLink (mobile badge and access-link endpoints); [ ] QrController.Index, QrAccessController.Enter, Confirm; QrImageController.Png.
- [ ] CamerasController.Live, GetHlsUrl, Stream.
- [x] DvrsController.Index, Create, Details, Edit, Delete, AddCamera, DeleteCamera (mobile DVR inventory and camera configuration APIs are available).
- [x] ReportsController.Index, ExportCsv (financial report and CSV export are available in the mobile report page); [ ] PresenceController.Heartbeat.

### SaaS and platform administration
- [x] SuperAdminHomeController.Index and SaasPlatformController.Index, Plans, DemoRequests (mobile currently supports platform overview and subscription read only).
- [x] SaasPlatformController.DemoRequests, UpdateDemoRequestStatus (mobile paged inbox and audited status update).
- [ ] SaasPlatformController.CreateTenant, Details, SetTenantStatus, CreatePlan, ClonePlan, TogglePlanStatus, AddMember, UpdateMemberRole, SetMemberStatus, ExtendSubscriptions, Payments, ReviewPayment, DownloadPaymentProof.
- [ ] TenantBillingController.Index, StartNewSubscription, SubmitPayment, DownloadProof.
- [ ] DemoRequestController.Index, Thanks.
- [ ] PermissionsController.Index, Toggle, ApplyTemplate.
- [ ] SystemHealthController.Index, ApplicationLogsController.Index, ExportCsv; AuditLogController.Index, ExportCsv.
- [x] SettingsController.Global, Building, Own (mobile settings API/UI added in this batch; remaining platform operational settings not represented by these three models remain under their owning controller).
- [ ] BackupController.Index, Create, RunNow, DeleteBackup, DownloadBackup, SaveScheduledSettings, PreviewRestore, ExecuteRestore, ExportAllJson, ExportJson, ExportExcel, DownloadTemplate, UploadExcel, ConfirmImport.
- [ ] LanguageController.Set; LanguageManagementController.Index, SaveLanguage, SaveTranslation, ScanSources, ExportCsv, ImportCsv.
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

## Current implementation note

The mobile API supports authentication/context/MFA challenge, profile, building inventory and apartment state actions, resident list/create/edit/move/status (PIN remains on verified individual enrollment), notifications (including mark-all-read), announcement publishing and resident announcement history, maintenance, wallet/deposit/invoice, polls, finance expense/revenue workflows, QR apartment badges and temporary access links, resident home summary, settings/MFA management, SuperAdmin overview/subscription reads, SuperAdmin account management with verified one-time PIN reset, SuperAdmin building/floor/apartment management, SuperAdmin demo request review, and authorized DVR/camera inventory and configuration. The home launchpad remains lightweight; resident summary and each feature load on demand. The remaining unchecked items are explicitly not represented as completed.
