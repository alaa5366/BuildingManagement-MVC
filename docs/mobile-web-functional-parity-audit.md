# Web ↔ Mobile Functional Parity Audit

**Repository:** `alaa5366/BuildingManagement-MVC`  
**Branch:** `main`  
**Audit basis:** static inspection of MVC controllers, MAUI page code-behind, MobileApiClient partials, and Mobile API endpoint registration.  
**Status:** baseline gap register; not a runtime certification. A page or endpoint existing in source does not prove that the complete workflow works end-to-end.

## Status definitions

- **Connected (static):** mobile page/client code contains a corresponding API call.
- **Partial:** some operations exist, but the web workflow is broader or mobile operations are incomplete.
- **Missing API:** the web operation was identified, but no corresponding mobile endpoint was found in the inspected endpoint registrations.
- **Verify:** source inspection alone cannot establish successful authorization, validation, persistence, file handling, or UI completion.

## Parity matrix

| Domain | Web capability / workflow | Mobile surface | Mobile API status | Assessment / action |
|---|---|---|---|---|
| Authentication & contexts | Phone/PIN login, context resolution, role-specific entry | Login/context flow | Present | **Verify** multi-context accounts, JWT scheme, expiry/refresh, and all role combinations. Preserve nested SuperAdmin → Admin → Resident impersonation and exact return path. |
| Resident home | Resident dashboard and resident services | ResidentHomePage | Present | **Verify** each dashboard action and deep link. |
| Apartments / building management | Apartment CRUD, status, roles and related building operations | BuildingManagementPage | Present | **Partial / Verify** against every MVC action, especially recovery QR and welcome/onboarding workflows. |
| Residents | List, add, edit, move, activate/deactivate and occupancy workflows | ResidentsPage | Present for core flows | **Partial:** mobile parity gaps identified for resident PIN change and delete; confirm migration/import and all occupancy edge cases. |
| Admins | Building administrator management | AdminsPage | Present | **Partial:** add, PIN change, delete and complete lifecycle parity need implementation/verification. |
| Identity governance | Person/account management, occupancy, role grants/revokes and archive | IdentityPage | Partial | **Gap:** inspected mobile page is substantially narrower than web. Add person create/update, account linking, occupancy start/end, role grant/revoke; retain archive semantics. |
| Finance | Income/expense and finance operations | FinancePage | Present | **Verify** complete CRUD and permission parity. Web delete vs mobile reversal is a deliberate accounting-policy difference unless product owner says otherwise; do not replace reversal with destructive delete. |
| Wallet / deposits | Resident wallet, deposit submission and receipt handling | WalletPage | Present | **Partial:** image upload exists, but receipt OCR parsing operation was not found in Mobile API. Add OCR endpoint/client/UI or explicitly document server-side alternative. |
| Payments / invoices | Payment review, invoice generation and invoice workflows | PaymentsPage, InvoicePage | Present in part | **Partial / Verify:** invoice validation and WhatsApp message preparation need parity review; test file download and payment state transitions. |
| Financial periods | Open/close/manage financial periods | FinancialPeriodsPage | Present | **Verify** permissions, closing rules and concurrency. |
| Maintenance | Requests and maintenance lifecycle | MaintenancePage | Present | **Verify** all web statuses, assignment, attachments and notifications. |
| Polls | Create/manage polls and voting | PollsPage | Present | **Verify** full administrator and resident workflows, deadlines and duplicate-vote protection. |
| Notifications / announcements | Notification and announcement management | NotificationsPage, AnnouncementsPage | Present | **Verify** read state, targeting, delivery and attachments. |
| Reports | Financial and operational reports | ReportsPage | Present | **Verify** report coverage, filters, export formats and authorization. |
| Accounts / permissions | Account administration and permission management | AccountsPage, PermissionsPage | Present in part | **Partial / Verify:** compare each web action, role assignment and permission boundary. |
| Settings / MFA | User settings and MFA setup/enable/disable/verify | SettingsPage and related pages | Endpoints present | **Security-critical verify:** confirm all settings/MFA endpoints require the mobile bearer scheme, not the default cookie scheme. Add authenticated integration tests for each operation. |
| Platform / tenants | Tenant creation, details, members, status and lifecycle | PlatformPage, PlatformBuildingsPage, PlatformBuildingDetailsPage | Partial | **Gap:** tenant creation and complete tenant detail/member workflows need explicit endpoint and UI parity review. |
| SaaS plans | Plan CRUD, activation/deactivation and subscription extension | PlansPage | Partial | **Gap:** clone-plan operation was not found in inspected mobile endpoints. Confirm all plan fields and subscription date rules. |
| Tenant billing | Tenant invoices and subscription payments | Tenant billing pages | Present in part | **Partial:** member administration and full billing lifecycle need parity review. |
| Backups | Backup listing, creation, restore and related controls | BackupsPage | Present | **Verify** actual backup/restore execution, authorization, progress and failure reporting. |
| Languages | Translation and language management | LanguagesPage | Present | **Verify** resource completeness, RTL behavior and safe editing. |
| Media / cameras / DVR | Camera and DVR configuration, live camera/media | CamerasPage, DvrsPage, LiveCamerasPage, CameraPlayerPage | Present in part | **Verify** stream compatibility, secure URLs, device permissions and error handling. |
| QR access | QR creation and access workflows | QR pages | Present in part | **Partial:** recovery QR and related apartment recovery flows need parity review. |
| WhatsApp | Templates and WhatsApp-related workflows | WhatsAppPage | Partial | **Gap:** source inspection showed template retrieval; verify/add template create, edit, delete and message preparation/sending as supported by web. |
| Presence | Presence/attendance workflows | PresencePage | Present | **Verify** all check-in/out and reporting rules. |
| Provisioning / phone corrections | Resident provisioning and phone correction workflows | ProvisioningPage, PhoneCorrectionsPage | Present | **Verify** approvals, audit trail and duplicate-phone edge cases. |
| Demo requests | Trial/demo request administration | DemosPage | Present | **Verify** all review and conversion actions. |
| Audit / system diagnostics | Audit events and operational diagnostics | Relevant platform/admin pages | Endpoints present in part | **Verify** mobile coverage, filters and SuperAdmin-only access. |

## Prioritized implementation backlog

### P0 — security and correctness gates

1. Audit every Mobile API endpoint for explicit mobile bearer authentication; fix any endpoint relying unintentionally on the default cookie scheme.
2. Add integration tests for login, context selection, JWT authorization, role isolation, MFA and settings.
3. Add regression tests for the complete nested impersonation round trip: SuperAdmin → Admin → Resident → Admin → SuperAdmin. Do not change this flow unless a test demonstrates a necessary fix.
4. Test finance and wallet state transitions, including reversal, deposit approval/rejection, duplicate submissions and audit history.
5. Verify file upload/download authorization and production storage paths.

### P1 — functional parity gaps

1. Identity Governance: person create/update, account linking, occupancy start/end, role grant/revoke.
2. Residents: PIN change and delete/archive semantics; complete import/migration workflows where available on web.
3. Admins: add, PIN change, deactivate/reactivate and delete/archive semantics.
4. Wallet: receipt OCR parsing endpoint, client method, upload flow, extracted-field review and safe failure handling.
5. QR: recovery QR lifecycle and resident welcome/onboarding actions.
6. WhatsApp: complete template lifecycle and supported message-preparation actions.
7. SaaS: tenant creation/details/member management and plan cloning.
8. Invoice: invoice validation and WhatsApp preparation where present in the web workflow.

### P2 — parity verification and polish

1. Complete action-by-action checks for reports, backups, translations, cameras/DVR, polls, maintenance and notifications.
2. Check Arabic RTL, English, French and German on every new/changed page.
3. Verify Android and iOS behavior independently, including camera, file picker, download, notifications and streaming.
4. Add observable error states and tests for offline, timeout, expired token and forbidden responses.

## Definition of done for each parity item

An item is complete only when all of the following are true:

- The web workflow and its business rules have been identified.
- A Mobile API endpoint exists with the correct HTTP verb, DTO validation and mobile bearer authorization.
- The mobile client calls the endpoint and the UI exposes the complete workflow.
- Role/tenant/building scoping is enforced server-side.
- Success, validation, forbidden, not-found, timeout and server-error states are handled.
- Automated tests cover success and relevant negative/security cases.
- Android and iOS are checked where platform-specific behavior is involved.
- No regression is introduced to impersonation, finance ledger integrity, localization or existing production workflows.

## Important audit limitations

This document records findings from static source inspection. It does **not** claim that every route has been exhaustively enumerated or that any listed operation has passed runtime testing. In particular, “Present” means source-level evidence of a page/client/API path, not proven production functionality. Before implementation, confirm each row against the complete MVC action set and endpoint registrations, then record exact file paths, endpoint routes and test names in the pull request/commit that closes the item.
