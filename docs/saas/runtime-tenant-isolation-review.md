# SaaS Runtime Tenant-Isolation Review

**Status:** Active implementation; tenant ownership/runtime isolation remains partial and is tracked in this review.
**Branch:** `main`
**Reviewed:** 2026-11-24

## Executive finding

The SaaS platform schema exists, but tenant isolation is not implemented in the request pipeline or business-data model. The current application must remain in single-tenant/legacy operating mode until the ownership backfill and runtime enforcement are implemented together. Adding a tenant claim or EF Core global query filter alone would not provide a safe boundary.

## Confirmed implementation facts

### 1. Tenant platform schema is currently disconnected from business roots

- `TenantEntity` and `TenantMembershipEntity` exist.
- `TenantMembershipEntity` links `TenantId` to canonical `AccountId`, with a unique tenant/account pair and membership role/status.
- `BuildingEntity` currently has no `TenantId`; its primary key remains the existing string `Id`.
- Floors, apartments, settings, categories and most operational/financial aggregates are rooted through `BuildingId` (including composite keys for floors/apartments).
- No tenant ownership FK currently protects a building or its descendants.
- Existing identity is canonicalized through `PersonEntity` and `UserAccountEntity`; role assignments retain their own building/apartment scopes.

**Consequence:** tenant ownership should be introduced first at the Building root, then propagated/enforced through composite tenant-consistent relationships or rigorously validated joins. Do not replace existing business IDs or flatten role scopes.

### 2. Authentication does not yet select or validate a tenant

- `AccountController.SignInCookieAsync` issues account, role, security-stamp, building, apartment and permission claims.
- It does not issue an active tenant/membership claim.
- `SessionRevalidator` validates the canonical account, security stamp, role assignments, building/apartment scope and MFA; it does not validate a tenant membership or tenant status.
- Admin sessions can carry multiple building claims. Resident sessions carry a building and apartment context.
- SuperAdmin is validated as a platform-level role and should remain outside ordinary tenant membership enforcement.
- Impersonation reconstructs and validates the initiating actor and target building/apartment, but has no tenant-boundary check yet.

**Consequence:** an active tenant must be resolved server-side from a verified account membership and verified building scope. A tenant identifier supplied by a URL, form, header, query string or unsigned session value must never be treated as authorization. Tenant switching must validate membership server-side and refresh the authenticated context.

### 3. Data access has multiple enforcement surfaces

- EF Core is registered with `AddDbContextFactory<AppDbContext>`; many services create independent contexts.
- `BuildingSqlStore` is registered Singleton and creates contexts through the factory. Its building reads/writes currently have no tenant parameter.
- Multiple domain services are registered Singleton and use the factory, including building, wallet, expenses, revenues, audit, residents, presence and other services. Their lifetimes must be reviewed against any scoped tenant context before injecting one.
- Direct SQL / ADO.NET and raw SQL paths were identified in the repository search and require per-method classification; an EF query filter will not cover them.
- Static caches, QR tokens, exports, generated documents and file paths also require ownership-aware keys and authorization.
- Platform-global tables (plans, features, languages and global configuration) must not be indiscriminately tenant-filtered.

**Consequence:** prefer an explicit scoped tenant context for request-bound operations, but pass an immutable, validated tenant scope explicitly to background jobs and non-request workflows. Refactor singleton services only where tenant-aware request state is required; do not inject scoped services into singletons.

### 4. Backup / restore is a cross-tenant critical boundary

- `BackupService` exports/restores a registry of entity collections using `IDbContextFactory<AppDbContext>`.
- The collection registry includes both tenant business data and platform/shared identity/configuration data.
- Restore sessions are held in a static in-process dictionary keyed by session token and associated with a user, not a tenant.
- `ScheduledBackupService` uses one global schedule record, a shared `Backups` directory, and one scheduled run over configured collections.
- `BackupScheduler` is a hosted background service that invokes the scheduled backup without a tenant iteration/context.
- Backup artifact/job metadata currently has no tenant ownership column.

**Consequence:** define separate platform disaster-recovery backups versus tenant-scoped customer exports/restores. Tenant restore must never restore platform identity, another tenant, subscription/payment records, or global configuration. Scheduled backup must be explicitly classified as platform-wide encrypted backup or per-tenant backup; the present global job must not be relabeled tenant-scoped without redesign.

### 5. Authorization semantics that must be preserved

- A canonical account may hold several roles and several building/apartment scopes.
- Resident access is tied to occupancy and a specific building/apartment.
- BuildingAdmin access is tied to explicit building role assignments.
- A user may be both a resident and a BuildingAdmin; these permissions must remain independent.
- Tenant membership roles (Owner, Administrator, BillingManager, Viewer) are organization-level capabilities and must not replace building/apartment roles.
- Platform SuperAdmin remains a separate platform authority and must be audited distinctly from tenant actors.

## Blocking design decisions before tenant enforcement

1. Define whether every tenant member may see all buildings or only buildings assigned by a separate building-level grant. Default to explicit building assignment; tenant membership alone must not manufacture business permissions.
2. Define tenant context selection for accounts belonging to multiple tenants, including safe switching and session invalidation.
3. Define resident tenant resolution through the active building/apartment and decide whether residents require explicit tenant membership or a derived, constrained membership model.
4. Define platform-global versus tenant-owned classification for every table, view, file family, cache, QR capability, audit stream and backup artifact.
5. Define platform DR backup and tenant export/restore as separate workflows with separate authorization and restore allowlists.
6. Complete direct SQL and raw SQL review before enforcing query filters or non-null tenant ownership.

## Safe implementation sequence

1. Complete entity/table and read/write path inventory, including SQL and file storage.
2. Add nullable `TenantId` to the Building root with a tenant FK and appropriate indexes; preserve current Building IDs.
3. Build deterministic first-tenant backfill and validation reports. Stop if any orphan or ambiguous business row exists.
4. Add tenant-consistent relationship constraints and indexes where SQL Server key design permits.
5. Implement scoped `ITenantContext` and a server-side resolver that verifies account, active membership, tenant status, selected building scope and subscription policy.
6. Integrate authentication, tenant switching, impersonation, MFA/session revalidation and authorization.
7. Apply tenant constraints to EF Core, direct SQL, background work, files, exports, QR, audit and financial workflows.
8. Add adversarial cross-tenant tests before enabling enforcement.
9. Apply migrations only to the three authorized local QA databases after the code and migration pass review. Production remains untouched pending separate explicit approval.

## Inspection boundary

This review records repository evidence and risks only. No schema, application code, data, local secrets, or production settings were changed during this review.


## 2026-11-23 — Tenant-aware sign-in and session boundary checkpoint

After adding nullable `Buildings.TenantId`, target-identity sign-in now resolves the tenant exclusively from the authenticated building scope (`AuthResult.BuildingIds`) and the database. It rejects missing building records, mixed assigned/unassigned building sets, cross-tenant building scopes, suspended/inactive tenants, and accounts without an active `TenantMembership`. It never accepts a client-supplied TenantId. A `tenant_id` claim is issued only after this resolution succeeds; unassigned legacy buildings continue without the claim. Platform SuperAdmin remains tenantless/platform-scoped.

`SessionRevalidator` now checks that a tenant claim matches an active tenant membership and every building in the principal belongs to that tenant. A legacy cookie without `tenant_id` is rejected as soon as any claimed building is assigned to a tenant, forcing re-authentication and preventing stale cross-tenant sessions. Impersonation preserves the initiating actor's tenant context through the encrypted backup stack, validates that actor against the tenant membership/building boundary, and includes the actor tenant in the impersonation validation cache key. Existing building/apartment role scopes and permission checks remain independent.

This checkpoint does not create tenants, memberships, subscriptions or payment records, and it does not assign any existing building. The three QA databases still have 3/5/1 unassigned buildings. Runtime enforcement is therefore dormant for legacy data until a reviewed tenant-to-building assignment is provisioned.


## 2026-11-23 — Tenant billing identity and payment data boundary

Tenant Owner/BillingManager access is now a dedicated `tenantbilling` principal derived from the canonical account's active tenant memberships after phone/PIN verification. It does not require a BuildingId and does not manufacture a Resident or BuildingAdmin role. A multi-tenant account receives distinct tenant contexts. The signed cookie carries `tenant_id` and `tenant_role`; `SessionRevalidator` checks account status/security stamp, exact active membership role, active tenant state and MFA. Revoking/suspending the membership or tenant invalidates the session. The customer billing service independently requires Owner or BillingManager membership for reads, submissions and proof downloads.

`ManualPayments` is tenant-owned through `(SubscriptionId,TenantId)` and `TenantId`; `PaymentProofs` is reached through its payment FK. Proof binaries are stored outside `wwwroot` under `App_Data/Private/PaymentProofs/{tenant-guid}/{payment-guid}/{random-file}`. The database stores only a generated storage key, safe original filename, detected content type, byte length, SHA-256 and uploader account. Storage keys are validated before file access, and proof retrieval rechecks the tenant membership or platform SuperAdmin boundary. One proof per payment is enforced by a unique index. Pending payment duplication is prevented per subscription by a filtered unique index.

Payment approval is a platform operation, not a tenant action. The review service independently verifies a current global-scope SuperAdmin grant. A serializable transaction updates the manual payment, subscription, license and tenant audit records together. Rejection does not mutate subscription/license state. Proof upload alone never changes entitlement. Current remaining risks: filesystem permissions/backup/retention and malware scanning must be configured for the hosting provider; no bank account or wallet instructions are configured; SQL Server integration tests for transactional rollback and concurrent payment submissions remain required before production.


## 2026-11-23 — Tenant billing identity and payment data boundary

Tenant Owner/BillingManager access is now a dedicated `tenantbilling` principal derived from the canonical account's active tenant memberships after phone/PIN verification. It does not require a BuildingId and does not manufacture a Resident or BuildingAdmin role. A multi-tenant account receives distinct tenant contexts. The signed cookie carries `tenant_id` and `tenant_role`; `SessionRevalidator` checks account status/security stamp, exact active membership role, active tenant state and MFA. Revoking/suspending the membership or tenant invalidates the session. The customer billing service independently requires Owner or BillingManager membership for reads, submissions and proof downloads.

`ManualPayments` is tenant-owned through `(SubscriptionId,TenantId)` and `TenantId`; `PaymentProofs` is reached through its payment FK. Proof binaries are stored outside `wwwroot` under `App_Data/Private/PaymentProofs/{tenant-guid}/{payment-guid}/{random-file}`. The database stores only a generated storage key, safe original filename, detected content type, byte length, SHA-256 and uploader account. Storage keys are validated before file access, and proof retrieval rechecks the tenant membership or platform SuperAdmin boundary. One proof per payment is enforced by a unique index. Pending payment duplication is prevented per subscription by a filtered unique index.

Payment approval is a platform operation, not a tenant action. The review service independently verifies a current global-scope SuperAdmin grant. A serializable transaction updates the manual payment, subscription, license and tenant audit records together. Rejection does not mutate subscription/license state. Proof upload alone never changes entitlement. Current remaining risks: filesystem permissions/backup/retention and malware scanning must be configured for the hosting provider; no bank account or wallet instructions are configured; SQL Server integration tests for transactional rollback and concurrent payment submissions remain required before production.


## 2026-11-23 — Explicit building assignment preserves scoped users

When a platform SuperAdmin explicitly assigns existing buildings during tenant provisioning, the provisioning transaction now derives tenant memberships for the active canonical users already scoped to those buildings: BuildingAdmin accounts become tenant `Administrator`; active resident accounts with matching active apartment occupancy become tenant `Viewer`; an account matching both retains its original roles and receives the tenant `Administrator` membership. The tenant Owner remains Owner. These membership records are not substitutes for or modifications to building/apartment role assignments. Users outside the selected buildings are not included. Resident Viewer membership permits the existing resident building session to pass the tenant boundary, but does not grant billing-portal access. Tenant Owner/Administrator/BillingManager can use the separate tenant portal; only Owner/BillingManager can submit payments and download receipts.


## 2026-11-23 — Membership lifecycle controls

Platform SuperAdmin can now add/reactivate, change role, suspend and revoke tenant memberships. These operations only mutate `TenantMemberships` and append tenant audit events; they do not grant, revoke or rewrite BuildingAdmin/Resident/Apartment assignments. Account eligibility requires an active canonical account, phone and supported active PIN credential. The service independently checks a live platform-scope SuperAdmin assignment. Last-active-Owner protection prevents demotion/suspension/revocation from leaving a tenant ownerless. Existing suspended/revoked membership rows are reactivated in place.


## 2026-11-23 — Subscription entitlement enforcement

Subscription access is evaluated against the latest subscription record, not an arbitrary historical open record. Trial expiry immediately switches the tenant to read-only. Paid period expiry enters a configurable PastDue grace period (default 7 days); default policy is read-only throughout grace. At grace end the subscription/license are marked Expired. `TenantSubscriptionReadOnlyMiddleware` blocks tenant business writes (HTTP 423) but preserves Account identity/recovery and payment submission, allowing renewal without deleting tenant data. An expired non-cancelled subscription can be reactivated only after platform approval of a new manual payment. A cancelled subscription is not reactivated. A suspended Tenant remains read-only and requires a platform operator to reactivate it before billing can proceed.


## Concurrent access and platform tenant status

- Building aggregate saves use SQL Server rowversion as an optimistic concurrency token. The mapper validates the snapshot token and forces a parent-row update even for child-only aggregate changes; EF's rowversion predicate then detects a competing write that occurs after the initial read. Child synchronization and the parent token update share one transaction, so a failed parent update rolls back the child changes.
- Independent finance workflows use their own rowversion, serializable transactions and/or idempotency constraints where applicable; they must not be serialized behind a process-local building-wide lock.
- Tenant platform suspension/reactivation is a serializable, rowversion-protected transition with a mandatory reason and atomic append-only tenant audit event.
- Application behavior must continue to assume multiple accounts, multiple browser sessions and multiple tabs are active concurrently. A process-local semaphore is not a cross-instance concurrency guarantee for the hosted SaaS deployment.
- Remaining review scope: exercise SQL Server-level simultaneous writes (not just EF InMemory tests), inventory remaining aggregate-style writes and ensure each user-facing stale-write path communicates a conflict/reload action.


## Subscription replacement and payment concurrency

- A cancelled subscription is not reactivated by payment. A tenant Owner/BillingManager must create a new subscription against an active plan; the replacement starts PastDue with its own expired license and remains read-only until a platform SuperAdmin approves payment.
- Replacement creation uses a serializable transaction and the filtered unique open-subscription index. Existing cancelled subscription, payment, proof, and license history remains intact.
- Billing history is tenant-wide across subscription terms. This prevents a new subscription from hiding prior receipts and review decisions.


## Multi-user and multi-screen concurrency review (2026-11-23)

- Each repository/service operation obtains its own `AppDbContext` from `IDbContextFactory<AppDbContext>`; the long-lived `BuildingSqlStore` does not share one mutable DbContext between concurrent requests.
- MVC write requests are serialized by `BuildingWriteLockFilter`/`KeyedLock` per building within one application process. Different buildings remain independent.
- The in-process keyed lock is not a distributed lock. Cross-instance protection for the building aggregate is provided by SQL Server `Buildings.RowVersion`: the loaded token is validated and every aggregate save forces a parent-row update so EF's rowversion predicate rejects a stale concurrent save. A stale token is surfaced as a concurrency conflict (HTTP 409 through the error endpoint).
- Financial target records use database transactions and idempotency/source unique keys. `FinancialPeriod`, `PaymentDeposit`, and `LedgerTransaction` have SQL Server rowversion mappings; posting/period creation paths use serializable transactions where required. Ledger entries are immutable postings under their parent transaction.
- Identity, apartment access, resident provisioning, presence and QR workflows also contain serializable transaction boundaries; these are separate from tenant membership and do not merge building/apartment roles into tenant membership.
- Tenant membership seat counting is now performed inside its serializable add/reactivate transaction. Existing active users remain usable when a plan limit is reduced; only new/reactivated membership is rejected when full.
- Existing unit tests cover same-key in-process lock serialization, independent-key concurrency, stale/missing building rowversion rejection, and plan-capacity rejection. The current membership tests use EF InMemory, which ignores transaction isolation; they do not prove SQL Server range-lock behavior.
- Before production, add/run SQL Server integration tests against the three local QA databases to verify simultaneous writes from separate DbContexts/app instances, stale aggregate updates, financial duplicate/idempotency races, and tenant seat-limit races. No production DB or production host was used for this review.

## 2026-11-23 — Shared data, file and background-work inventory checkpoint

### Verified repository paths and current boundaries

- `BuildingSqlStore` is a long-lived service using a fresh `AppDbContext` per operation. Its `GetAllAsync`, `GetSummariesAsync` and `GetSummariesWithCountsAsync` methods intentionally return platform-wide building lists and do not apply a tenant predicate. Keep these methods restricted to platform workflows or add explicit tenant-scoped alternatives before using them for tenant-facing building selection. `FindBuildingIdByApartmentAsync` is also a global lookup and must only be called after an independently authorized apartment context.
- DVR persistence is rooted by `MediaDevices.BuildingId` and the reviewed `DvrsController` compares the requested building with the signed `buildingId` claim for non-SuperAdmin users. `DvrService` reads devices/channels by building and stores credential references against the device/building. This is a useful building boundary, but stream-session issuance, revocation and MediaMTX deployment/network isolation still require a dedicated end-to-end review.
- `BackupService`, `ScheduledBackupService` and `BackupScheduler` operate on platform-wide collections and a single global backup folder (`Backups`). `BackupController` is platform SuperAdmin-only. This is intentionally not a tenant plan feature. A tenant export/restore must be a separate implementation with a tenant-owned collection allowlist, tenant-specific artifact metadata, restore validation and explicit rollback tests; do not expose the existing global backup controller to tenant users.
- `ApplicationLogQueryService` reads a shared `logs/serilog` directory and is a platform operations capability, not tenant business audit history. Keep it separate from `AuditLogController` and `audit_logs` entitlement.
- Tenant payment proof binaries are written outside `wwwroot` beneath `App_Data/Private/PaymentProofs/{tenant-guid}/{payment-guid}/...`; the storage key is generated and the download path rechecks tenant membership/platform authorization. Host filesystem ACLs, backup/retention and malware scanning remain deployment requirements.
- `CloudinaryService` now uploads new wallet receipts with authenticated delivery and stores the public ID rather than a public CDN URL. Application receipt endpoints enforce building scope and resident apartment scope before server-side retrieval. Legacy Cloudinary `upload` assets may still be reachable through previously copied URLs until a separately approved asset migration/revocation is completed; do not claim legacy URL revocation is complete.
- A repository scan found direct SQL entry points in `AuditLogger` (`FromSqlRaw`), `InvoiceService` (`FromSqlInterpolated`) and two `ResidentsService` write paths (`ExecuteSqlRaw`). Their parameterization and complete building/tenant predicates still need individual review; no blanket claim of raw-SQL isolation is made here.
- The registered background workers are `TenantSubscriptionLifecycleService` and `BackupScheduler`. The former is tenant/subscription lifecycle work; the latter is platform-wide backup work. Any future tenant-specific background task must carry a server-derived tenant ID and must not infer tenant ownership from arbitrary serialized job payloads.

### SQL Server concurrency test gate

The SQL Server integration suite was executed against each of the three allowlisted local QA databases (`BuildingManagement_RestoreTest`, `BuildingManagement_DeepQA_20261120`, `BM_QA_MFA_20261121`): **4/4 passed on each database (12/12 executions total), with zero failures and zero skips**. Coverage includes a real SQL Server backup/restore round trip, rollback after a foreign-key failure, stale `Buildings.RowVersion` rejection across independent DbContexts, and rejection of a tenant claim targeting another tenant's building. The tests use uniquely named fixtures and clean those fixtures in `finally`; no migrations were applied. This verifies the covered SQL Server paths only: concurrent tenant-seat/`MaxUsers` races, simultaneous payment submission/approval races, and separate application-instance behavior remain untested.

### Remaining work from this checkpoint

1. Add real SQL Server concurrency tests for simultaneous tenant membership additions at the `MaxUsers` boundary, payment idempotency/approval races, and operations originating from independent service scopes/app instances.
2. Review each raw SQL statement and every tenant-facing `BuildingSqlStore` call site; add explicit ownership predicates or a scoped store API where needed.
3. Decide and implement private/signed storage for Cloudinary receipt assets and tenant-scoped retention/export rules for tenant payment proofs.
4. Complete DVR streaming/session isolation and background-worker ownership review.
5. Apply entitlement-aware visibility to dashboard cards/topbar shortcuts as well as the shared sidebar; route authorization remains the security boundary meanwhile.
6. Do not enable tenant-scoped backup/restore or tenant plan backup entitlement until its separate isolation and rollback implementation is complete.

## 2026-11-23 — Additional authentication discovery and CCTV stream boundary findings

- `AccountController.LoginResident` and `LoginAdmin` currently repopulate their pre-authentication building selectors from the global `BuildingsService.GetSummariesAsync()` list. The POST handlers do authenticate against the selected building/apartment and the canonical identity service, so this is not by itself a credential bypass; however, the pre-authentication UI reveals building names/numbers across all tenants. Decide whether this directory is intentionally public. If not, replace it with a tenant/customer key discovery flow or a phone-first, non-enumerating authorized-building selection challenge before onboarding production tenants.
- `AuditLogger`'s SQL Server keyset query is parameterized and adds the `BuildingId` predicate whenever a building-scoped query is requested; the tenant-facing `AuditLogController` must continue deriving that value from the signed building context. A null building filter is platform-wide and must remain restricted to platform SuperAdmin workflows.
- `InvoiceService` uses parameterized `FromSqlInterpolated` with `BuildingId`, `ApartmentId` and `MonthKey`, and its invoice lookup is protected by a serializable transaction. `ResidentsService`'s dynamic SQL repoints canonical account foreign-key references using code-owned table/column identifiers and parameterized account IDs; it is a global identity-maintenance operation and must remain platform-only. These findings narrow the raw-SQL review but do not replace call-site authorization tests.
- CCTV now uses an authenticated MVC HLS proxy: `GetHlsUrl` returns an application URL, and every playlist/segment request rechecks the caller role, building claim and `dvr_cctv` entitlement. Playlist URI references are rewritten to the application proxy and path traversal/absolute paths are rejected. Unit tests cover the HLS resource path policy. This reduces copied-link bypass through the application, but the raw MediaMTX origin must still be firewalled to the application network (otherwise a client who discovers the origin can bypass MVC). The proxy has not yet been exercised against a live MediaMTX server/real playlist in this environment; that end-to-end validation remains a production gate. `MediaAccessSessions` remains a legacy revocation table and is not currently used for proxy authorization because each HLS request is authenticated afresh.



## Public login and correction lookup privacy (2026-11-24)
Anonymous login/correction workflows still require building/floor/apartment selection. The public responses are now minimized: building names and apartment labels are not rendered/exposed, apartment lookup returns apartment numbers only, and lookup endpoints send no-store cache headers while retaining the configured lookup rate limit. This is data minimization, not authentication; building identifiers and floor/apartment numbers remain discoverable by design to support sign-in. Do not include resident names, phone numbers, occupancy status or tenant identifiers in these anonymous lookup responses. A future invitation/code-based discovery flow could remove broad enumeration entirely.

## Resident wallet receipt privacy
New receipt uploads and in-app delivery are now protected by authenticated Cloudinary delivery plus application authorization checks. Previously uploaded Cloudinary `upload` assets remain a separate migration/revocation concern: old copied CDN URLs may continue to work until those assets are explicitly changed or revoked. No legacy Cloudinary assets were mutated in this review.


## Wallet receipt delivery hardening (2026-11-24)

- New wallet receipt uploads now request Cloudinary `authenticated` delivery and `authenticated` access mode. Receipt metadata records the delivery type and Cloudinary public ID; the public CDN URL is no longer stored in the new receipt record.
- Resident and building-admin receipt display now uses application endpoints. The endpoint resolves the deposit from the database and checks the signed building scope; the resident endpoint additionally requires the exact apartment claim. Unknown, cross-building and cross-apartment deposit IDs return not found.
- The application retrieves the asset server-side using a Cloudinary-generated signed URL. It validates the Cloudinary host, rejects redirects, caps the response at 12 MiB, validates the returned media type and image signature, and sends no-store/no-cache headers.
- Wallet statement and admin history view models now carry the deposit ID for receipt navigation instead of the CDN URL. Audit-log enrichment exposes only a receipt-present flag; receipt URLs are redacted from audit metadata.
- Tests cover the resident apartment boundary, admin building boundary, invalid asset-folder ownership and receipt URL suppression. Full test suite passed: 803/803; application build passed with 0 warnings and 0 errors.
- **Legacy asset caveat:** previously uploaded assets remain Cloudinary `upload` delivery assets unless separately migrated at Cloudinary. The application no longer emits their direct CDN URLs in wallet/audit views and serves them through the authorization-checked proxy, but an old URL copied before this change may still work until that asset is changed to authenticated delivery or otherwise revoked. Do not claim legacy CDN revocation is complete.
- No Cloudinary asset mutation, database migration, QA database update, production-host change or data deletion was performed. A controlled migration of existing Cloudinary assets and verification of old URL revocation remains a separate deployment task.


## SQL Server cross-instance concurrency follow-up — 2026-11-24

A real SQL Server race test exposed a deadlock when two independent application scopes attempted to add the final tenant seats concurrently. Serializable isolation and the existing membership indexes prevented an over-limit commit, but could elect one transaction as a deadlock victim and surface an exception to the caller.

`TenantMembershipManagementService` now acquires a transaction-owned SQL Server application lock scoped to the tenant (`BuildingManagement:TenantMembership:{TenantId}`) before evaluating or changing membership state. The same lock is used by add/reactivate, role update and status update operations so seat counts and last-active-owner invariants serialize across application instances. The lock is released automatically when the transaction commits or rolls back. Non-SQL Server test providers skip the SQL-specific lock and retain their provider transaction behavior.

The SQL Server integration suite now includes:
- Concurrent additions from independent service instances at `MaxUsers=2`; exactly one addition succeeds and active membership count remains two.
- Concurrent pending-payment inserts from independent context factories; the unique pending-payment index allows exactly one row for a subscription.
- Existing backup/restore round trip, restore rollback, rowversion stale-write rejection and cross-tenant building-claim rejection.

Latest SQL Server integration result: 6/6 passed on each approved local QA database (18/18 total). The suite uses unique fixtures and cleanup; no migrations were applied. Full solution tests remain 809/809 passing.

This closes the previously documented SQL Server membership seat-race gap and adds direct evidence for independent-context payment idempotency. It does not yet prove concurrent approval/rejection races against two live web processes or distributed coordination for other building-scoped operations.


## SQL Server cross-instance concurrency follow-up — 2026-11-24

A real SQL Server race test exposed a deadlock when two independent application scopes attempted to add the final tenant seats concurrently. `TenantMembershipManagementService` now acquires a transaction-owned SQL Server application lock scoped to the tenant before evaluating or changing membership state. Add/reactivate, role update and status update operations share the same lock. Non-SQL Server test providers skip this SQL-specific lock.

Latest-subscription reads use `CreatedAtUtc DESC, SubscriptionId DESC` as a deterministic fallback. Replacement subscription creation guarantees its `CreatedAtUtc` is at least one database precision step (1 ms for the current `datetime2(3)` mapping) later than the previous cancelled subscription. A QA database audit found no existing per-tenant `CreatedAtUtc` ties.

`TenantBillingService` uses transaction-owned SQL Server application locks for tenant subscription/payment-submission workflows and each payment review (`BuildingManagement:SaasTenant:{TenantId}` and `BuildingManagement:SaasPayment:{PaymentId}`). This serializes independent web instances before checking pending state or applying an approval/rejection.

The SQL Server integration suite covers concurrent additions at `MaxUsers`, concurrent pending-payment inserts, concurrent approval/rejection from independent `TenantBillingService` instances, backup/restore round trip, restore rollback, rowversion stale-write rejection and cross-tenant building-claim rejection.

Latest SQL Server integration result: 7/7 passed on each approved LocalDB QA database (21/21 total). Full solution unit/component suite: 809/809 passed. No schema migration was introduced.


## Tenant feature request-scope binding — 2026-11-24

`PlanFeatureAuthorizationFilter` now rejects tenant-context requests when an explicit `buildingId` route or query parameter, or any value in `buildingIds`, differs from the signed `buildingId` claim. Platform SuperAdmins outside tenant context retain platform-wide access. Unit tests cover both route and query tampering. This closes the mismatch between the trusted building claim checked by the feature gate and an alternate building identifier supplied by the request; action-level review of JSON/form body identifiers remains part of the broader ownership inventory.


## 2026-11-24 — SuperAdmin-controlled building assignment and SaaS access gate

The operating model is platform-controlled onboarding: a platform SuperAdmin can inspect and manage every building, assign an unassigned building to a Tenant, and provision or manage that Tenant's subscription. SuperAdmin access is not gated by customer subscription state.

Every non-SuperAdmin authenticated building-scoped request is now checked against persisted `Buildings.TenantId`. Customer sign-in itself also fails for an unassigned building, so users do not receive a session that can only reach 403 responses. An unassigned building is denied regardless of whether the database contains any tenants; there is no pre-first-tenant legacy-access window and no `Saas:AllowLegacyUnassignedBuildings` compatibility bypass. A tenant-assigned building requires an exact signed `tenant_id` match and an active tenant membership. Subscription state then determines whether customer writes are allowed or the tenant is read-only. Account identity/recovery routes remain available.

This middleware is an application-level access gate. It does not itself assign buildings, create subscriptions, modify financial data, or delete customer records. The middleware tests cover unconditional denial of unassigned buildings to customer sessions, platform SuperAdmin bypass, and missing/mismatched tenant context. Build and test execution must be confirmed in the local development environment before this checkpoint is considered verified.
