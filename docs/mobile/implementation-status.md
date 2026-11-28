# BuildingManagement Mobile — implementation status

Last updated: 2026-11-26

## Current working milestone

- [x] Building-admin financial reports page with 6-month, 12-month, current-year and all-period ranges; summary metrics, monthly breakdown, expense-category totals, debtors/creditors and audited CSV export.

- [x] Mobile-only solution and separate ASP.NET Core 10 API host
- [x] Shared request/response contracts
- [x] .NET MAUI single client for Android and iOS
- [x] SDK 10.0.404 pinned under `src/global.json`; existing MVC remains .NET 8
- [x] Android JDK 17 and Android SDK 36 installed on the paired Windows workstation
- [x] Resident phone/PIN sign-in through canonical identity service
- [x] Building administrator phone/PIN sign-in through canonical identity service
- [x] Multi-building / multi-apartment context selection
- [x] Optional admin MFA: if the existing account has MFA enabled, mobile login requires TOTP or a one-time recovery code; disabled admin MFA does not force enrollment
- [x] SuperAdmin mobile sign-in with mandatory authenticator enrollment and device-bound MFA challenge (TOTP/recovery code)
- [x] JWT access tokens and hashed, device-bound rotating refresh tokens
- [x] Refresh replay detection, expiry and revocation
- [x] Revalidation of current identity, security stamp, selected role/building/apartment and tenant on refresh
- [x] Resident/admin notification inbox, unread count and mark-as-read using existing notification service and permission evaluator
- [x] Building administrator can publish an announcement to all active apartments; closed/disabled apartments are excluded and each resident receives an independently read-tracked inbox item
- [x] Resident apartment-scoped maintenance requests and building-wide notices
- [x] Resident maintenance request submission with active-apartment/building validation
- [x] Building-admin maintenance status updates with permission checks and immutable status history
- [x] Permission-checked SuperAdmin platform overview for tenant and subscription totals
- [x] Resident wallet balance, posted transaction history and pending deposits through the canonical ledger projection
- [x] Building-admin wallet summary with current financial period totals and pending/resolved deposit counts
- [x] Mobile wallet read endpoints enforce the wallet subscription feature and role-specific permissions
- [x] Resident deposit submission uses the canonical pending-deposit workflow, current apartment claim, active resident assignment, open financial period and idempotent command ID; pending submissions never change the ledger balance
- [x] Building administrators can review pending deposits scoped to their building and confirm them only with `deposit.confirm` permission; confirmation posts through the canonical ledger workflow
- [x] Resident invoice issuance uses the building-local financial period and stores/reuses an immutable invoice snapshot scoped to the authenticated apartment
- [x] Resident invoice PDF download uses the existing QuestPDF renderer, Cairo fonts and authenticated apartment scope; PDF responses are private/no-store
- [x] Resident receipt image upload uses the existing authenticated Cloudinary storage, content sniffing and 12 MB limit; metadata is attached only to the matching pending deposit/apartment
- [x] Resident and authorized same-building administrators can retrieve receipt images through an ownership-checked endpoint; no Cloudinary URL is exposed
- [x] Mobile polls reuse the canonical eligibility and anonymous ballot service; resident voting is one-time per active apartment and administrators can create polls for active apartments
- [x] Mobile wallet UI exposes resident deposit submission, optional receipt upload, invoice PDF opening, and administrator pending-deposit review/receipt viewing/confirmation
- [x] Mobile poll UI supports resident voting and authorized administrator poll creation
- [x] SuperAdmin MFA verification timestamp included in access tokens and preserved during refresh rotation
- [x] Arabic, English, French and German UI strings; RTL for Arabic
- [x] Secure token storage using MAUI SecureStorage
- [x] API OpenAPI contract
- [x] Separate local development database `BuildingManagement_MobileSessions_Dev` created and API-owned refresh/MFA tables applied
- [x] Local API user-secrets configured; the existing local MVC encryption key was copied without printing it
- [x] Seven mobile tests pass, including local SQL integration coverage for refresh-token replay revocation and device-bound, five-attempt MFA challenges
- [x] Android target builds cleanly on Windows

## Remaining before a customer-ready release

- Financial reporting is now exposed in the mobile UI; audit-log browsing/export remains outstanding.

1. Extend announcements with scheduling, attachments and explicit acknowledgement tracking; immediate building-wide announcements and per-apartment read receipts are implemented.
2. Complete the remaining finance actions: deposit cancellation/edit/reversal and richer statement filters. Secure receipt upload/viewing and invoice PDF delivery are now implemented.
3. Extend poll management with close/reopen controls and more detailed result/eligibility views. Resident voting, duplicate-vote prevention, active-apartment eligibility and administrator poll creation are implemented.
4. Add broader building administrator operations and SuperAdmin tenant/subscription management beyond the protected overview.
5. Add push notifications with FCM/APNs, device registration, opt-out and token rotation.
6. Add offline read cache and conflict-safe synchronization; do not queue financial, voting or access-control writes blindly.
7. Extract the canonical identity/authentication boundary from the MVC executable into a dedicated shared library for clean independent backend versioning.
8. Add API integration tests against isolated SQL Server databases, including MFA challenge replay, refresh replay, tenant isolation and permission denial.
9. Build/sign iOS on a Mac with Xcode; configure Android release signing and store metadata.
10. Run accessibility, localization, performance, security and end-to-end tests with representative resident/admin accounts.

## Current local validation

- Mobile solution restore succeeds.
- Mobile solution build succeeds on Windows using SDK 10.0.404 and the installed Android SDK/JDK: 0 warnings, 0 errors.
- Mobile tests: 7 passing.
- Main MVC tests: 934 passed, 9 skipped (SQL Server integration tests requiring the approved QA connection), 0 failed.
- Existing MVC test suite: 934 passed, 9 skipped, 0 failed. The skipped cases require the approved SQL Server QA test connection.
- Mobile test project has 7 passing tests. SQL integration coverage uses the isolated local mobile-session database; set `BM_MOBILE_SESSIONS_TEST_CONNECTION` to run the SQL integration tests.
- API liveness/info/readiness endpoints return success locally; protected profile/notification endpoints return 401 without a bearer token.
- No production database, production web host, Firebase/APNs project, store account or production signing key was modified.
