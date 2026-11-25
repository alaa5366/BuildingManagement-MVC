# BuildingManagement Cloud — Implementation & Migration Plan

**Baseline:** Single production SQL Server database on MonsterASP.NET; 14-day trial; monthly/annual plans; manual payment approval.

## Repository workflow

- Work on feature/saas-single-db-tenant-foundation.
- Promote through integration/saas-single-db-2026-11 for combined validation.
- Do not merge directly to main or deploy to MonsterASP.NET from the feature branch.
- Local execution/build/test/database validation will be completed when the owner's development PC is connected.
- GitHub source edits and review do not count as a successful local build or test run.
- Never run a production database migration as part of this work.

## Local database roles

The real production database remains protected. The three available local test copies will be assigned as follows when the PC is available:

1. Development copy — iterative schema/model work.
2. Migration rehearsal copy — full legacy-data backfill and rollback rehearsal.
3. QA/demo copy — multi-tenant isolation, trial, billing and regression scenarios.

These are local validation resources only. MonsterASP.NET still receives one production database.

## Phase 0 — Repository and schema inventory

- Inventory all EF entities, table mappings, composite keys, foreign keys and indexes.
- Inventory direct SQL, BuildingSqlStore, BuildingSqlMapper, raw SQL, views and stored procedures.
- Inventory all singleton/scoped services, static state, caches and hosted jobs.
- Classify each record as platform-global, tenant-owned, building-owned, apartment-owned, account-owned, or derived.
- Map all business entities to their tenant ownership path.
- Identify backup/export/import/restore formats and their tenant implications.
- Produce a signed-off data ownership matrix before schema enforcement.

**Exit criteria:** no unclassified persistent table or data access path remains.

## Phase 1 — Platform schema and tenant identity

- Add tenant, membership, plan, plan-feature, subscription, license, payment, payment-proof metadata and tenant audit entities.
- Add model configuration, constraints, indexes and DbSets.
- Define tenant context resolution from authenticated membership.
- Keep legacy single-tenant behavior explicitly compatible during the additive stage.
- Add model and service unit tests.

**Exit criteria:** model builds; schema migration is additive; no current business operation is silently filtered or denied.

## Phase 2 — First-tenant backfill design

- Design a deterministic first-tenant bootstrap for the current real customer.
- Backfill buildings first, then dependent records through verified foreign-key relationships.
- Preserve all existing IDs, financial entries, posted ledger immutability, audit history, ownership and occupancy periods.
- Add preflight checks for missing parents, ambiguous ownership, orphan records and cross-building references.
- Generate before/after row-count and financial reconciliation reports.

**Exit criteria:** dry-run reports show zero unexplained records, zero cross-tenant references and exact financial reconciliation.

## Phase 3 — Tenant-aware runtime

- Introduce request-scoped tenant context and authorization policies.
- Make tenant membership selection explicit for multi-tenant accounts.
- Apply tenant constraints in EF queries and all direct SQL/data-store access paths.
- Review and refactor singleton services that cache customer-specific state.
- Scope QR, files, notifications, audit, logs, exports, backup and restore.
- Add tenant-aware background-job execution.

**Exit criteria:** cross-tenant access tests fail closed across MVC, services, SQL, files, jobs and exports.

## Phase 4 — Trial and licensing

- Implement 14-day trial activation with idempotency and server timestamps.
- Implement subscription lifecycle and monthly/annual terms.
- Implement server-side feature entitlements and configurable limits.
- Implement configurable expiration and grace/read-only behavior.
- Preserve read/export access according to policy; never delete tenant data on expiry.

**Exit criteria:** lifecycle transition tests cover trial start/replay/expiry, paid activation, renewal, past-due, suspension and cancellation.

## Phase 5 — Manual billing and SuperAdmin console

- Customer subscription request and payment instructions.
- Protected payment-proof upload and metadata.
- SuperAdmin payment review queue.
- Atomic payment approval + subscription activation/renewal + audit.
- Customer and platform subscription dashboards.
- Idempotency and duplicate-payment protection.

**Exit criteria:** no customer can self-approve a payment or activate a paid subscription by editing a request.

## Phase 6 — Demo tenant and onboarding

- Seed synthetic demo data only.
- Demo credentials and role scenarios.
- Trial onboarding for a new tenant.
- Customer admin invitation and membership.
- Prevent demo-to-production data leakage and demo privilege escalation.

**Exit criteria:** demo and customer tenants are isolated; trial is exactly 14 days and cannot be reset by replay.

## Phase 7 — Regression, security and release readiness

- Full existing test suite.
- Tenant isolation matrix for all record types and routes.
- SQL integration tests against the designated local QA database.
- Backup/export/restore tenant-boundary tests.
- Finance immutability and reconciliation checks.
- Concurrency, duplicate requests and multi-instance considerations.
- MonsterASP.NET deployment compatibility review.

**Exit criteria:** build and all tests pass locally; migrations apply and rollback/recovery are rehearsed on local test copies; no production migration has run.

## Phase 8 — Production cutover (separate approval)

- Take and verify a full production backup.
- Prepare a maintenance window and exact deployment/migration commands.
- Run preflight checks and record the production baseline.
- Apply the approved additive/backfill migration.
- Verify row counts, financial reconciliation, tenant isolation and health checks.
- Keep a tested restore/rollback route.
- Enable paid customer onboarding only after post-deployment verification.

**Hard gate:** production cutover and any production database update require a separate explicit go/no-go decision after local validation. No production action is authorized by this development plan.


## Current execution checkpoint — 2026-11-23

- SaaS foundation migration is present and was applied to the three authorized local QA databases: `BuildingManagement_RestoreTest`, `BuildingManagement_DeepQA_20261120`, and `BM_QA_MFA_20261121`.
- Initial runtime inspection is documented in [runtime-tenant-isolation-review.md](runtime-tenant-isolation-review.md).
- The current business root `BuildingEntity` has no tenant FK/column; tenant memberships are not yet incorporated into authentication/session validation.
- Existing account sessions preserve account identity, role and building/apartment scope. Those scopes must remain independent from tenant membership.
- Direct SQL/data-store access, singleton services, QR/files and background jobs remain in the Phase 0/3 review scope.
- Backup/restore is currently database-wide/shared-folder oriented and must be split conceptually into platform disaster recovery and tenant-scoped customer operations before tenant access is enabled.
- Phase 0 is **in progress**, not complete. No tenant runtime enforcement or first-tenant backfill has been enabled.


## 2026-11-23 — Repository data-ownership evidence checkpoint

Added `docs/saas/data-ownership-inventory-evidence.md` after reviewing the active `AppDbContext` DbSets, explicit table/view mappings in the four model-configuration files, C# raw-SQL/custom-store paths, background services, static caches, and checked-in migration SQL artifacts. The report classifies current model areas and records unresolved legacy/migration-only objects. This is a repository evidence checkpoint only: no TenantId backfill, global query filters, runtime enforcement, schema changes, data changes, or production access were performed. The next gate is read-only catalog reconciliation and data-integrity inspection on the three approved local QA databases.


## 2026-11-23 — Read-only QA catalog reconciliation

The three approved QA databases were queried read-only. Each has 90 tables, 0 views, 102 enabled/trusted foreign keys, 87 enabled/trusted check constraints, 0 stored procedures, and 39 applied migrations ending at `20261123191724_SaasPlatformFoundation`. `DBCC CHECKCONSTRAINTS WITH ALL_CONSTRAINTS` reported no violations. All SaaS foundation tables are empty; `Buildings.TenantId` does not exist; no tenant/backfill has been created. Database row counts differ materially, so all mapping/exception work must remain database-specific. The EF mapping for `vw_ApartmentWalletMovements` has no corresponding database view in any QA catalog and is recorded as a separate pre-existing discrepancy. See `docs/saas/data-ownership-inventory-evidence.md` for the detailed evidence and gate decision. The next phase is per-database read-only ownership/orphan analysis; no enforcement or backfill is authorized by this checkpoint.


## 2026-11-23 — Row-level ownership gate

Read-only scans were run per database for every table with `BuildingId` and every table with both `BuildingId`/`ApartmentId`. RestoreTest: 1,894 building-scoped rows, 223 null/blank scope values, 3 missing Building parents; 264 apartment-scoped rows, 9 null apartment values, 5 missing composite apartment pairs. DeepQA: 2,119 / 225 / 3 and 330 / 10 / 5 respectively. BM_QA_MFA: 4 building-scoped rows, no missing parent references, and no apartment-scoped rows. Optional nulls are not automatically defects. The missing Building/Apartment references are in PresenceSessions; all inspected sessions are currently status=0, have no AccountId, are not ended, and have not reached expiry. AuditEvents contain 13/16 null-building Business events plus 120 null-building Legacy events; LegacyOperationalRecords has 86 null-building identity/permission evidence rows (81 UserPermissions, 5 Users). Both data-bearing DBs have 1,482 LegacyDataMigrationMap rows, with a coarse check finding 8 missing target table/key values. All findings and caveats are in `docs/saas/data-ownership-inventory-evidence.md`. First-tenant backfill remains blocked until a reviewed building-to-customer/company mapping exists; database co-location is not proof of one Tenant. No data was changed.


## 2026-11-23 — Nullable Building tenant ownership foundation

Added nullable `BuildingEntity.TenantId`, optional FK to `Tenants`, and `IX_Buildings_TenantId`; retained `Buildings.Id` as the sole PK and did not alter any child composite keys. Migration `20261123194943_AddBuildingTenantOwnership` was applied successfully to all three QA databases. Verified unassigned building counts remain 3 / 5 / 1, and migration history + FK + index are present in each. No tenant records were created and no backfill occurred. Build succeeded (0 warnings, 0 errors); 741 tests passed, 0 failed. The original local user-secret connection was restored. See the detailed evidence report. Next: tenant membership/selection and session revalidation design, preserving legacy no-tenant sessions until a reviewed tenant assignment is available.


## 2026-11-23 — Tenant-aware authentication/session enforcement

Implemented server-side tenant resolution during target-identity sign-in: derive from the authenticated building IDs, require all buildings in the session to belong to one tenant, and require active membership + active tenant status. Only then is `tenant_id` issued as a signed cookie claim. Legacy unassigned buildings retain the no-tenant path; platform SuperAdmin remains platform-level. Session revalidation now rejects missing/mismatched tenant claims, inactive membership/tenant, and building ownership mismatch. Impersonation carries and restores the original actor's tenant claim and binds it into the validation cache key. Build succeeded (0 warnings, 0 errors); 748 tests passed, 0 failed. This is not a tenant UI/provisioning flow and no Tenant/Membership rows or building assignments were created. Next: platform-controlled tenant provisioning, owner membership, subscription trial, plan selection, and audited building assignment, with strict transaction and authorization tests.


## 2026-11-23 — Atomic tenant provisioning service

Added and registered `TenantProvisioningService`. It requires a currently active platform-scoped SuperAdmin, an active canonical owner account, an active configured subscription plan, and explicitly selected unassigned building IDs. In one serializable transaction it creates the Tenant, Owner membership, 14-day Trial subscription, active trial License, Tenant audit events, and only the explicitly selected Building.TenantId assignments. It rejects invalid tenant keys, duplicate keys, unavailable owners/plans/buildings, plan building-limit overflow, and already-assigned buildings. No plan is auto-seeded, no existing building is auto-assigned, and no tenant was provisioned in QA. Tests cover atomic record creation, platform authorization, already-assigned buildings and plan limits. Build succeeded (0 warnings, 0 errors); 752 tests passed, 0 failed. Next: platform SuperAdmin UI for plan configuration and reviewed tenant provisioning, followed by subscription/manual-payment lifecycle.


## 2026-11-23 — Platform SuperAdmin SaaS workspace

Added a SuperAdmin-only `/SaasPlatform` workspace and dashboard entry. The workspace provides tenant portfolio summaries, tenant details (buildings, canonical memberships, subscriptions and recent tenant audit history), subscription plan catalog, plan creation/deactivation, and tenant provisioning. The provisioning form only offers active plans, active canonical accounts and currently unassigned buildings; building assignment remains explicit. Plan creation requires administrator-entered currency and monthly/annual prices, enforces input bounds and rejects annual pricing above twelve monthly payments; no default commercial prices are seeded. Deactivating a plan affects new tenant provisioning only; existing subscriptions retain their snapshotted terms. The controller independently verifies the platform-scoped SuperAdmin role at the service boundary for tenant creation. `dotnet build BuildingManagementMvc.slnx --no-restore` succeeded with 0 warnings/errors and the full test suite passed: 752 passed, 0 failed. No database schema or data was changed in this UI checkpoint.


## 2026-11-23 — Tenant billing sign-in and manual payment lifecycle

Added a separate `tenantbilling` authentication context sourced from active canonical `TenantMemberships`, not from Building/Apartment role assignments. Phone/PIN authentication can now offer one tenant context per membership, including tenant owners with no building assignment; multi-tenant accounts select the intended tenant. The selected TenantId and membership role are resolved from the database, included in signed claims, and revalidated against active membership/tenant status. Tenant billing contexts require MFA under the existing privileged-account policy. Tenant Owner provisioning now requires an active canonical account with a phone number and active PIN credential so the owner can actually sign in; the platform owner picker applies the same eligibility filter.

Added tenant billing page and manual payment workflow. The customer selects Monthly or Annual; amount/currency are derived server-side from the assigned plan and are not accepted from client input. One pending payment per subscription is enforced in application logic and by filtered unique index `UX_ManualPayments_Subscription_Pending`. Proof upload is mandatory, limited to 10 MB and PNG/JPEG/PDF by file signature, stored under `App_Data/Private/PaymentProofs` outside `wwwroot` with random storage names and SHA-256 metadata. Proof download is tenant Owner/BillingManager scoped or platform SuperAdmin scoped; viewers cannot download proofs. Each payment has at most one proof via `UX_PaymentProofs_Payment`.

The platform payment review queue permits only platform SuperAdmins. Approval validates the active tenant, current subscription state and non-revoked license, then updates payment review fields, subscription status/cycle/price/period, license validity and append-only tenant audit events in one serializable transaction. Trial conversion starts the paid period at approval time; renewal extends from the existing period end when it is still in the future. Rejection records the reviewer and reason but does not change subscription or license state. Cancelled/expired subscriptions and revoked/missing licenses cannot be reactivated by this payment flow.

Schema migrations added:
- `20261123201527_SaasManualPaymentBillingCycle` — persist the requested Monthly/Annual cycle on a manual payment.
- `20261123201617_SaasPendingPaymentUniqueness` — one pending payment per subscription.
- `20261123202805_SaasPaymentBillingCycleConstraint` — database check constraint restricts requested cycle to Monthly/Annual.
- `20261123203253_SaasUniquePaymentProofPerPayment` — one proof per payment.

All four billing migrations were applied and verified on the three authorized local QA databases only: `BuildingManagement_RestoreTest`, `BuildingManagement_DeepQA_20261120`, and `BM_QA_MFA_20261121`. Verification confirmed the billing-cycle column, filtered pending-payment index, unique proof index and latest migration history in each database. The original `ConnectionStrings:Default` user secret was restored after the updates. No tenant, subscription payment or proof rows were created in QA. No production database was accessed.

Operational follow-ups before production: configure the private proof-storage location and permissions for the hosting provider; define proof retention/backup and malware scanning; configure and publish verified bank/wallet/cash collection instructions; test upload/download and transaction rollback against SQL Server (the automated service tests use EF InMemory); and define expired/cancelled subscription reactivation/new-subscription policy. Build/test results are recorded after the final verification run.


## 2026-11-23 — Preserve existing building users during explicit tenant assignment

Tenant provisioning now inventories active, non-archived canonical accounts attached to the explicitly selected buildings. Active building-scoped `admin` / `building-admin` assignments create a separate TenantMembership with role `Administrator`; active resident assignments are included as `Viewer` only when a matching current apartment occupancy exists. If the same account is both a building administrator and resident, the tenant membership is `Administrator`; the original Resident and BuildingAdmin role assignments and apartment scopes are not changed. The tenant Owner remains `Owner`. Each generated membership is written in the same serializable tenant-provisioning transaction and gets a tenant audit event. No accounts outside the explicitly selected buildings are included and no global backfill is performed.

The dedicated `tenantbilling` sign-in context is offered only to Owner, Administrator and BillingManager memberships. Viewer memberships exist to satisfy the tenant boundary for resident sessions but do not create a billing portal sign-in option. Tenant Administrator can view subscription/payment status read-only; only Owner and BillingManager can submit payments or download proof. Internal platform review notes are not exposed in the tenant payment history.

Final verification for this checkpoint: `dotnet build BuildingManagementMvc.slnx --no-restore` succeeded with 0 warnings and 0 errors; `dotnet test BuildingManagementMvc.slnx --no-build --no-restore` passed 761 tests, 0 failed. The four payment migrations remain applied and verified on all three local QA databases. No production database was accessed.


## 2026-11-23 — Platform tenant membership administration

Added tenant membership management to the SuperAdmin tenant details page: add/reactivate an existing canonical account, change tenant role, suspend or revoke membership, and inspect contact/status details. Eligible accounts must be active and have a phone plus an unrevoked, supported PIN credential. Membership changes are tenant-audited and never alter BuildingAdmin, Resident, or Apartment role assignments. The service independently checks the platform-scoped SuperAdmin grant and uses serializable transactions; the last active Owner cannot be demoted, suspended or revoked. Re-adding a suspended/revoked account reactivates the existing membership row instead of creating a duplicate. No schema change or QA data mutation was needed.

Verification: build succeeded with 0 warnings/errors; full test suite passed 764/764 (0 failed). Membership tests cover add/reactivate, role update, suspension, audit events, non-platform denial and last-owner protection.


## 2026-11-23 — Trial/paid subscription lifecycle and read-only enforcement

Added `TenantSubscriptionLifecycleService` as a hosted worker (default hourly) and `TenantSubscriptionAccessService` with a short-lived entitlement cache. Trial expiry transitions the subscription and license to Expired immediately. A paid Active subscription whose period ends transitions to PastDue with a configurable grace end; default grace is 7 days and default access during grace is read-only. When grace ends, subscription and license become Expired. Configuration: `Saas:GracePeriodDays` (default 7, clamped 0–90), `Saas:ReadOnlyDuringGrace` (default true), and `Saas:LifecycleIntervalHours` (default 1, clamped 1–24).

`TenantSubscriptionReadOnlyMiddleware` runs after authentication and before authorization. It evaluates the latest subscription and blocks tenant POST/PUT/PATCH/DELETE requests with HTTP 423 while read-only, except Account identity/recovery operations and `TenantBilling/SubmitPayment`. A layout banner explains the read-only state and links tenantbilling principals to billing. The middleware does not delete or hide existing customer data. Trial/expired subscriptions remain visible in billing; Owner/BillingManager can submit a new payment for an expired (but not cancelled) subscription, and platform approval reactivates its subscription/license with a fresh period. Cancelled subscriptions are not reactivated by this flow; a new-subscription workflow remains a follow-up.

Verification: lifecycle tests cover trial expiry, paid grace transition, configurable read-only behavior, expiration, no tenant data deletion, and HTTP 423 enforcement while preserving payment submission. Billing tests cover renewal after trial expiry. Build succeeded with 0 warnings/errors; full suite passed 768/768 (0 failed). No schema migration or QA database mutation was required for this lifecycle checkpoint.

Remaining policy boundary: a platform-suspended Tenant is read-only and cannot submit payment until a platform operator reactivates the Tenant; the platform tenant status control is not yet implemented. SQL Server integration tests for real transaction rollback/concurrent approval and hosting-provider file storage/backup controls remain required before production.


## Platform tenant suspension/reactivation checkpoint (2026-11-23)

- Added a platform-only tenant lifecycle service for Active <-> Suspended transitions.
- Both transitions require an operator reason (10-500 characters) and append a tenant audit event in the same database transaction.
- Archived tenants are terminal in this workflow; Provisioning tenants cannot be toggled through the operational control.
- Tenant data, memberships, buildings, financial history, payment proofs and licenses are not deleted or rewritten by suspension/reactivation.
- Tenant rowversion protects against concurrent platform operators; a stale update is returned as a conflict instead of silently overwriting another operator's change.
- Added a SuperAdmin-only control to the tenant details page, with explicit confirmation and required reason.
- Reactivation restores tenant access only subject to existing subscription/license lifecycle checks; it does not itself approve payment or bypass expiry/read-only rules.
- Validation at this checkpoint: solution build succeeded (a concurrent test process briefly held localized output files, producing MSB3026 retry warnings); targeted tenant status tests passed 3/3. Full suite is being rerun after the XML documentation coverage fix.
- No schema migration or QA database update was required.


## Cancelled subscription replacement checkpoint (2026-11-23)

- Tenant Owner or BillingManager can start a replacement subscription only when the latest subscription is Cancelled and the tenant is Active.
- The tenant selects an active plan and monthly/annual cycle; amount and currency are resolved server-side.
- A replacement subscription is created in PastDue/read-only state with a new, separate expired license. No access is granted until a platform SuperAdmin approves a manually submitted proof.
- Approval uses the existing serializable payment review transaction and activates only the new subscription/license. A previously revoked license is never reactivated.
- Pending payments block replacement creation to avoid leaving a payment request attached to an obsolete cancelled subscription.
- Billing history now spans all subscriptions for the tenant, rather than hiding payment records from cancelled terms.
- No schema migration or QA database update was required; the existing open-subscription filtered unique index protects the replacement creation race.
- Targeted TenantBillingService tests passed 7/7; full suite and final commit validation remain in progress.

- Final validation for the cancelled-subscription replacement checkpoint: `dotnet build BuildingManagementMvc.slnx --no-restore` succeeded with 0 warnings/0 errors; `dotnet test BuildingManagementMvc.slnx --no-build --no-restore` passed 772/772. No schema migration or QA database update was required.

## Plan resource limit enforcement checkpoint (2026-11-23)

- Enforced `SubscriptionPlan.MaxUsers` when provisioning a tenant, counting the canonical owner plus distinct explicitly auto-mapped building administrators and active residents. An account with multiple scoped roles is counted once.
- Enforced `MaxUsers` on tenant membership add/reactivation, counting only active tenant memberships; suspended/revoked memberships do not consume seats. Existing active memberships are not blocked by a lower limit, but no additional member can be added until capacity is available or the plan is upgraded.
- Membership capacity check executes inside the existing serializable transaction, alongside the tenant membership insert and audit event, to protect concurrent administrators adding different accounts.
- Added a regression test proving that a full plan blocks a new member without writing either a membership or an audit event.
- `MaxBuildings` remains enforced during initial tenant provisioning. Existing buildings and memberships are never removed when plan limits are lowered.
- PlanFeatures remains a separate next checkpoint: its feature-key registry and per-feature enforcement must be defined before enabling feature gates; unknown feature keys will not be granted by default.
- No schema migration or QA database update was required.
- Validation for this resource-limit checkpoint: `dotnet build BuildingManagementMvc.slnx --no-restore` succeeded with 0 warnings/0 errors; full `dotnet test BuildingManagementMvc.slnx --no-build --no-restore` passed 773/773. Targeted membership tests passed 4/4.

## Plan feature catalog and entitlement foundation (2026-11-23)

- Added a server-owned feature-key catalog: `maintenance`, `polls`, `wallet`, `whatsapp`, `qr_access`, `reports`, `backup`, and `audit_logs`.
- Platform SuperAdmin plan creation now explicitly selects included features. Feature keys, names and descriptions are normalized from the server catalog; client-supplied feature metadata is not trusted.
- Plan and feature rows are inserted in one serializable database transaction. Plan catalog displays the enabled feature names.
- Added `TenantFeatureEntitlementService` to evaluate a known feature against the tenant's latest subscription and plan. Unknown feature keys, missing configuration, inactive tenants, expired/cancelled/suspended subscriptions and disabled features all fail closed.
- Feature grants are evaluated from the latest subscription, not from a tenant-supplied plan identifier. Existing subscriptions keep their plan reference; no schema change or QA DB update was required.
- This is the entitlement foundation only: existing module controllers are not yet globally feature-gated. Apply explicit feature enforcement at each module boundary after the ownership inventory identifies tenant-scoped routes, including background jobs and APIs, to avoid breaking legacy non-SaaS accounts.
- Validation: `dotnet build BuildingManagementMvc.slnx --no-restore` succeeded with 0 warnings/0 errors; `dotnet test BuildingManagementMvc.slnx --no-build --no-restore` passed 777/777, including four new feature-entitlement tests. No migrations or QA DB updates were needed.

### Tenant module feature enforcement

- Added an authorization filter driven by the server-owned feature catalog and applied it to tenant-scoped maintenance, polls, wallet, WhatsApp, QR administration, reports and audit-log controllers (including resident routes where applicable).
- The filter resolves entitlement from the authenticated `tenant_id` claim and the latest persisted subscription; it never accepts a tenant or plan ID from request input.
- A missing tenant claim cannot bypass the gate for an already assigned building: the filter checks the building's persisted TenantId and denies the request. Legacy unassigned buildings continue to operate without SaaS feature restrictions. Platform SuperAdmin retains platform-wide access when no building scope is selected.
- Anonymous QR scan endpoints and platform-wide backup administration are not gated by this tenant module filter. Tenant-scoped backup/restore must be isolated and moved behind the backup entitlement before it is exposed to tenants.
- Added authorization-filter tests for assigned-building missing-claim denial, legacy unassigned-building compatibility and platform SuperAdmin access.
- Validation after module gating: build succeeded with 0 warnings/0 errors; full test suite passed 780/780. No schema migration or QA database update was required.
### Feature catalog completeness review (2026-11-23)

The initial eight-feature list was incomplete. The application already contains a dedicated DVR/CCTV module (`DvrService`, `DvrsController`, `CamerasController`) for DVR device configuration, attached camera management and live HLS streaming via MediaMTX. Added `dvr_cctv` to the server-owned plan catalog and applied its entitlement gate to both management and live-camera controllers.

Expanded the plan catalog to cover the other implemented tenant-facing business modules discovered in the controller/navigation/permission inventory: building and apartment management, resident management, expenses, revenues, financial categories, invoices, in-app notifications and presence/activity, in addition to the original maintenance, polls, wallet, WhatsApp, QR, reports and audit-log modules.

Platform-only capabilities (global backup/restore, platform logs/health, SuperAdmin account governance, impersonation, global settings, language administration, database maintenance/sync and SaaS billing/plan administration) are not commercial tenant feature toggles. The existing `BackupController` is SuperAdmin-only and global-oriented; it must not be sold as a tenant backup feature until tenant-isolated backup/restore is implemented and validated. Anonymous QR confirmation endpoints are not protected by tenant feature filters; only authenticated tenant QR management is a candidate for the QR entitlement.

The catalog additions do not yet mean every listed module is fully enforced. Each controller/action must be reviewed for building/tenant context and gated safely; legacy unassigned buildings must remain compatible. This inventory is the baseline for the remaining entitlement enforcement work.
## Tenant plan-feature enforcement inventory (2026-11-23)

The server-owned plan catalog contains 17 commercial feature keys. The current MVC enforcement coverage is:

| Feature key | Enforced entry points | Scope notes |
| --- | --- | --- |
| `building_management` | `AdminAptsController`, `BuildingsController.Details` | Apartment/floor administration for a selected building; platform building creation and tenant assignment remain SuperAdmin operations. |
| `resident_management` | `AdminResidentsController`, `AdminAptsController`, `PhoneCorrectionController.Index/Review` | Resident records and apartment-linked resident workflows. |
| `building_settings` | `SettingsController.Building` GET/POST | Building-specific operational, financial and workflow configuration; personal/global settings remain outside the tenant feature gate. |
| `maintenance` | `MaintenanceController`, `ResidentMaintenanceController` | Admin and resident maintenance workflows. |
| `polls` | `PollsController`, `ResidentPollsController` | Admin and resident poll workflows. |
| `wallet` | `WalletController`, `ResidentWalletController` | Admin and resident wallet workflows. |
| `expenses` | `ExpensesController` | Building-scoped expense workflows. |
| `revenues` | `RevenuesController` | Building-scoped revenue workflows. |
| `financial_categories` | `CategoriesController` | Building-scoped category configuration; platform SuperAdmin remains a platform operator. |
| `invoices` | `InvoiceController.Download`, `InvoiceController.Qr` | Signed public invoice verification is intentionally not gated. |
| `whatsapp` | `WhatsAppController`, invoice WhatsApp action, notification Compose/Publish | WhatsApp-specific workflows require both the relevant module context and existing permission checks. |
| `notifications` | `NotificationsController` | In-app notification inbox and read-state workflows. |
| `qr_access` | `QrController`, `QrImageController`, `BuildingsController.GenerateQuickQr` | Authenticated QR management/generation; anonymous signed QR access confirmation remains a separate public workflow. |
| `dvr_cctv` | `DvrsController`, `CamerasController` | DVR devices, cameras and video-stream configuration. |
| `presence` | `PresenceController` | Authenticated heartbeat endpoint. |
| `reports` | `ReportsController` | Tenant report workflows. |
| `audit_logs` | `AuditLogController` | Tenant business audit-log interface. |

The authorization filter now verifies that a signed `tenant_id` claim matches the selected building's persisted `TenantId` before evaluating plan entitlements. Platform SuperAdmins operating outside an explicit tenant context retain platform access; explicit tenant-context requests are checked against the tenant's plan. Legacy buildings with no tenant assignment remain unaffected by SaaS plan gates. Multiple feature requirements can be applied to one controller/action.

Important remaining boundaries:
- Tenant-side building creation and assignment are not yet self-service; provisioning and assignment remain platform-controlled. Do not interpret `building_management` as a completed tenant building-provisioning workflow.
- `QrAccessController` anonymous token confirmation and `InvoiceController.Verify` remain public only through their existing signed-token/signature validation; they are intentionally not blocked by authenticated plan filters.
- Global backup/restore, platform application logs, system health, identity governance, impersonation, platform settings and SaaS administration remain platform-only and are not tenant plan features.
- A plan can be copied into a separate new version from the Plans page. This avoids silently changing entitlements or price snapshots for tenants already subscribed to the source plan. New versions are available for future provisioning; reassignment of existing tenants is a separate controlled workflow.
- This inventory is controller-entry-point coverage, not proof that every raw SQL, background job, file path, backup or integration is tenant-isolated. The broader ownership inventory and SQL Server cross-instance integration validation remain open work.

Feature visibility note: the shared sidebar now loads the tenant's enabled feature set once and hides module links that are not in the current plan. For an assigned building with a missing/invalid tenant claim it fails closed; legacy unassigned buildings and platform SuperAdmins outside tenant context retain the existing menu. Some dashboard cards and topbar shortcuts still need feature-aware presentation. Direct route authorization remains authoritative regardless of menu visibility.


### Dashboard entitlement behavior
- The building administrator dashboard now requires the uilding_management entitlement. It loads wallet and presence summaries only when wallet and presence are enabled; corresponding cards, apartment values, last-seen indicators, and quick links are hidden when not entitled.
- Apartment detail AJAX uses the same feature set to avoid querying financial ledger or presence data when those modules are not licensed. Invoice, WhatsApp welcome message, QR, resident detail/management, and wallet shortcuts are shown only when their respective entitlements are enabled.
- The resident dashboard avoids wallet, polls, notifications, and maintenance reads when the matching feature is disabled, and hides the corresponding sections. Its all-module quick-action strip is shown only when every linked feature is included.
- These dashboard checks complement endpoint authorization; they do not replace action-level [PlanFeature] checks. Legacy unassigned buildings and platform SuperAdmin behavior follow the documented entitlement resolver rules.

### Subscription trial and term administration (2026-11-25)

- Tenant provisioning now defaults to **no free trial**. A platform SuperAdmin may explicitly enable a trial and choose 1-90 days or a specific future UTC calendar end date (up to one year ahead).
- Provisioning without a trial creates a payment-required subscription state and an inactive license. It does not silently grant tenant access; the existing manual-payment approval workflow remains the activation path.
- The platform tenant portfolio supports a bulk extension for up to 100 active tenants, and each tenant detail page supports a single-tenant extension. Extensions accept 1-3650 days and require an operator reason (10-500 characters).
- Extension dates are appended to a future subscription end date, or start from the current UTC time for an already-ended term. Existing in-progress period start dates and license validity starts are preserved so an extension does not interrupt current access.
- The operation updates subscription and license terms in one serializable transaction and writes one tenant-scoped Subscription.TermExtended audit event per tenant. It does not create, approve, alter or delete payment records. Revoked licenses are never reactivated by this operation.
- No database schema change is required; existing subscription, license and audit columns are reused. No database migration or production database update is needed for this milestone.