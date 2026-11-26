# BuildingManagement Mobile — Architecture & Delivery Plan

**Status:** Initial design baseline — repository review only  
**Date:** 2026-11-26  
**Repository:** `alaa5366/BuildingManagement-MVC`  
**Branch:** `main`

## 1. Approved product decisions

- Ship on Android and iOS.
- Build one mobile application with role-aware experiences for Resident, Building Admin, and platform SuperAdmin.
- Build a new, independently hosted ASP.NET Core Web API backend.
- Reuse the existing BuildingManagement business rules, canonical identity model, tenant boundaries, and data rather than reimplementing business behavior in the mobile client.
- Keep the current MVC web application operational and independently deployable.

## 2. Repository findings (read-only)

The reviewed `main` head was `91499e60eff99d52062be8b2c7778d82eeb22848` (2026-11-25, “Fix impersonation tenant context and presence concurrency”).

- The existing web project is `BuildingManagementMVC.csproj`, targets `.NET 8`, and uses EF Core SQL Server 8.0.10.
- The solution is `BuildingManagementMvc.slnx`; the existing test suite is under `Tests/`.
- The application currently uses cookie authentication (`bm_auth`) and session state. The inspected repository search found no `[ApiController]`, `ControllerBase`, JWT bearer registration, JWT package, Firebase Admin integration, or explicit API controller routes.
- `Program.cs` has a non-browser request response path for `/api`, but this alone does not constitute an implemented mobile API.
- Authentication is custom and centralized around `IdentityAccountAuthenticationService`, `AuthResult`, and `SessionRevalidator`. Resident/admin credentials use phone + PIN with building/apartment context; SuperAdmin uses the platform email identity flow and its MFA policy.
- Canonical identity is represented by `Persons`, `UserAccounts`, `UserCredentials`, role assignments, and scoped apartment/building grants. A person may have multiple account contexts; phone number must not be treated as a globally unique account key.
- SaaS entities already include tenants, memberships, plans, subscriptions, and tenant lifecycle state. Tenant context is resolved and validated server-side; mobile clients must never submit a trusted TenantId.
- `AuthorizationEvaluator` is the existing permission evaluation boundary. Mobile endpoints must invoke the same server-side authorization/resource-scope rules rather than trusting role names or client-supplied IDs.
- Existing business capabilities include finance/wallet/invoices, maintenance, polls, notifications, QR, presence, media/DVR, backup and SaaS administration. These are not automatically mobile-ready; each endpoint needs an explicit contract and authorization review.

## 3. Target solution shape

Create a separate mobile/API area in the same repository and solution, without changing the MVC host's runtime behavior:

- `src/BuildingManagement.Mobile.Api/` — ASP.NET Core Web API host, authentication middleware, versioned routes, OpenAPI, health checks, rate limiting, and API composition.
- `src/BuildingManagement.Mobile.Contracts/` — request/response DTOs, validation contracts, and versioned public API shapes. No EF entities or database models exposed.
- `src/BuildingManagement.Mobile.Application/` — mobile use cases and orchestration boundaries. Reuse existing domain/application services where safe; extract shared logic incrementally instead of copying business rules.
- `src/BuildingManagement.Mobile/` — .NET MAUI Android/iOS application, role-aware navigation, localization, secure session storage, and API client.
- `Tests/BuildingManagement.Mobile.Tests/` — API, authorization, token lifecycle, contract, and mobile-use-case tests.

The API must be independently runnable and deployable. The MVC site remains a separate host. Any temporary reference to existing application assemblies must be explicitly documented and treated as a transitional adapter, not a permanent dependency on MVC controllers/views or static web state.

## 4. Authentication and session design

1. Implement explicit API sign-in flows using the existing canonical authentication service; do not duplicate password/PIN verification.
2. Preserve the existing identity distinctions: resident phone + PIN with building/apartment context, building-admin phone + PIN with building context, and SuperAdmin email + configured MFA requirements.
3. Return a short-lived signed access token and a rotating opaque refresh token. Persist only a cryptographic hash of each refresh token, with account, tenant/context, device/session identifier, expiry, rotation/reuse detection, and revocation metadata.
4. Use a distinct API token validation scheme. Do not repurpose the MVC authentication cookie as a mobile bearer token.
5. Resolve tenant, building, apartment, role assignment, permissions, and account context on the server after authentication/context selection. Reject ambiguous or mixed scopes.
6. Revalidate account status, security stamp, role/grant validity, tenant membership/status, and selected resource scope on refresh and protected requests according to a documented cache/revocation policy.
7. Support logout-current-device and revoke-all-sessions. Never store access or refresh tokens in plain preferences or logs.
8. Apply rate limits to login, PIN challenge, refresh, and sensitive actions. Return consistent Problem Details responses without leaking account existence or credential state.

**Important:** Existing cookie/session code is browser-oriented. It must not be assumed to provide bearer-token authentication or mobile refresh-token lifecycle.

## 5. Authorization and tenant isolation

- The mobile app is an untrusted client. All IDs, role names, tenant claims, and resource references supplied by it are inputs to validate, never authorization evidence.
- Resolve the authenticated account and active context from server-side records.
- Reuse `AuthorizationEvaluator` and the existing permission catalog/resource descriptors where applicable.
- Enforce both tenant membership and building/apartment-level grants. Tenant membership does not replace building/apartment authorization.
- Apply scope checks to every read and write, including attachments, receipts, notifications, QR/media sessions, exports, and financial operations.
- Keep posted ledger entries, issued invoice snapshots, and audit events immutable according to existing rules.
- SuperAdmin endpoints must use explicit platform-level authorization and must not inherit a customer tenant context.
- Add negative tests for cross-tenant, cross-building, cross-apartment, revoked membership, suspended tenant, stale role, and replayed refresh-token scenarios.

## 6. API contract and initial release scope

Use versioned routes under `/api/v1/`, JSON DTOs, consistent validation, pagination, correlation IDs, and Problem Details. Do not expose EF entities, SQL details, internal exception messages, or MVC view models.

**MVP 1 — Foundation**
- Health/readiness endpoints (no secrets or infrastructure details in public liveness responses).
- Sign-in, context discovery/selection, refresh, logout, and current-user profile.
- Current account's authorized building/apartment contexts and permission summary.
- Localization/culture selection and device registration for push notifications.
- Audit/correlation logging and API rate limiting.

**MVP 2 — Resident**
- Building announcements and notification inbox/read state.
- Resident invoices, wallet/ledger read views, and payment status.
- Maintenance request creation, attachments, status timeline, and comments.
- Poll list, eligibility, ballot submission, and results subject to existing poll policies.
- Resident profile and permitted household/apartment details.

**MVP 3 — Building Admin**
- Dashboard summaries and operational alerts.
- Resident/apartment lookup within authorized buildings.
- Maintenance assignment and status workflow.
- Announcement/notification composition under permission checks.
- Finance summaries and approved actions only; preserve ledger command workflows and immutability.

**MVP 4 — Platform SuperAdmin**
- Tenant/customer portfolio, subscription status, and demo-request visibility.
- Explicitly authorized platform operations only. Do not put all web SuperAdmin screens into the first mobile release.

## 7. Mobile client requirements

- One app with navigation and feature visibility derived from the server's current authorized context and permissions.
- Context switcher for users with multiple valid building/apartment/admin contexts; changing context must obtain a fresh server-authorized context/token, not just change local labels.
- Arabic/English/French/German localization, RTL correctness, and culture persistence.
- Secure storage backed by Android Keystore and iOS Keychain; biometric unlock may protect local re-entry but does not replace server authentication.
- Push notifications via Firebase Cloud Messaging for Android and APNs delivery for iOS, with device-token registration, rotation, opt-out/preferences, and tenant-safe recipient resolution.
- Offline support initially limited to safe cached read-only data. Never queue financial, voting, access-control, or other sensitive writes for blind replay.
- Accessible layouts, low-bandwidth behavior, resilient upload handling, and clear session-expired/re-authentication UX.

## 8. Hosting and framework decision gate

The repository currently targets .NET 8, but the mobile/API target framework must be selected after checking the actual build workstation workloads and MonsterASP.NET hosting support. Prefer a supported LTS release (currently .NET 10) for new projects if the deployment host supports it. Do not silently pin a new production API to an unsupported runtime, and do not upgrade the existing MVC production application as part of this mobile foundation without a separate tested plan.

Before choosing hosting topology, verify:
- Whether MonsterASP.NET supports a separately deployed ASP.NET Core Web API on the selected runtime.
- API subdomain, TLS, CORS allowlist, request-size limits, reverse-proxy/forwarded-header behavior, and persistent Data Protection/key storage if needed.
- Background delivery requirements for push notifications and whether a separate worker is required.
- Secrets configuration outside source control.

## 9. Delivery sequence and gates

1. **Local workstation readiness:** confirm clean/understood Git state, SDKs, MAUI workloads, Android SDK/emulator, Xcode/macOS availability for iOS signing/builds, and current solution/test baseline.
2. **Detailed domain/API inventory:** map each selected use case to existing service methods, resource descriptors, permission keys, tenant scope, DTOs, and tests.
3. **API skeleton:** create the API/contracts/application projects, OpenAPI, health checks, structured logging, configuration validation, and CI build.
4. **Authentication vertical slice:** sign-in/context selection, access/refresh token rotation, revocation, and comprehensive security tests.
5. **Resident vertical slice:** profile/context, announcements, notifications, and maintenance read/create flow.
6. **Finance and polls:** only after endpoint-level permission and immutability tests.
7. **Admin and SuperAdmin slices:** deliver incrementally by validated use case.
8. **Mobile UI and device testing:** Android first for early feedback, then iOS build/signing and store readiness; both platforms remain in the product scope.
9. **Release:** staged API deployment and mobile beta, telemetry review, store submissions, rollback plan.

## 10. Safety and change controls

- Initial repository inspection is read-only. No application code, database schema, production data, or deployment configuration was changed by this design.
- No production database connection, migration, deployment, or credential operation is authorized by this plan.
- Any required schema change (such as refresh-token/device registration persistence) must be additive, reviewed, generated and tested against approved local QA databases first.
- Do not commit secrets, signing certificates, service-account JSON, APNs keys, production connection strings, or real user data.
- Keep changes on the agreed `main` branch; inspect local status before synchronizing or editing. Never discard unrelated local work.
- Require build and full relevant tests before merging/releasing; report only commands actually executed and their actual results.

## 11. Immediate next actions

When the paired development workstation is online:

1. Inspect `D:\Projects\BuildingManagement-MVC` status and current `main` head; do not reset or clean unrelated changes.
2. Confirm installed .NET SDKs and MAUI workloads; check Android SDK/emulator and whether a macOS build/signing machine is available for iOS.
3. Pull only with fast-forward after confirming the working tree is safe.
4. Run the existing baseline build and tests before creating projects.
5. Inventory the exact login/context selection methods, permission/resource descriptors, tenant checks, and service dependencies needed for the first API vertical slice.
6. Finalize runtime/hosting choice and then implement the API skeleton on a tested local branch/worktree while preserving the agreed main-only workflow.

**Current gate:** architecture baseline drafted; implementation is blocked only on local workstation availability and the framework/hosting compatibility checks above.
