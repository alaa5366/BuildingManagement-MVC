# SaaS Tenant Data Ownership — Initial Inventory

This is an initial repository-based inventory, not a claim that every table has been fully reviewed. It must be completed before adding mandatory tenant filters or enforcing non-null TenantId.

## Known architectural roots

| Area | Existing root / key | Initial ownership classification | Required review |
|---|---|---|---|
| Buildings | BuildingEntity.Id (string) | Tenant-owned root | Assign one TenantId per building; preserve existing IDs |
| Floors / apartments | Composite keys include BuildingId | Building-owned | Ensure parent building belongs to same tenant |
| Building settings / categories | BuildingId relationship | Building-owned | Validate all FKs and raw SQL joins |
| Persons / user accounts | PersonEntity, UserAccountEntity | Platform identity with tenant memberships | Do not force one tenant per person/account |
| User role assignments | Account + role + scope | Tenant/building/apartment scoped by assignment | Preserve multiple roles and scopes |
| Ownership / occupancy / access grants | Apartment/building relationships | Building/apartment-owned | Enforce same-tenant parent relationships |
| Financial periods | BuildingId | Building-owned | Preserve accounting period identity |
| Deposits / ledger / entries | Building and period references | Building-owned financial records | Preserve immutable posted ledger and provenance |
| Maintenance / polls / QR | Building/account relationships | Building-owned | Scope every token, query and write |
| Notifications / presence | Account and optional building references | Tenant/account scoped | Prevent cross-tenant recipient leakage |
| Audit events | Actor + optional BuildingId | Tenant audit or platform audit | Separate platform events from tenant business events |
| Backups / restores / media | Job/artifact/device references | Tenant-owned or platform-managed | Enforce tenant-bound artifact authorization |
| Languages / translations / global settings | Global keys/configuration | Platform-global unless proven otherwise | Do not attach tenant filters indiscriminately |
| Application logs | File-backed diagnostic logs | Operational/platform logs | Add safe tenant correlation without leaking secrets |

## Known non-EF / indirect access paths

- Data/BuildingSqlStore.cs
- Data/BuildingSqlMapper.cs
- Any raw SQL in controllers/services.
- BackupService table/type registry and backup serialization.
- Hosted BackupScheduler and other background tasks.
- Singleton services registered in Program.cs.

These must be reviewed before tenant enforcement. An EF Core global filter does not protect direct SQL, raw ADO.NET, files, static caches or background work.

## Required inventory completion

For each persistent table/view/file family, record:

- Primary key and candidate tenant ownership path.
- All foreign keys and whether they are tenant-consistent.
- Every read/write entry point.
- Whether access is through EF, raw SQL, a view, file storage or background job.
- Whether the record is platform-global or customer-owned.
- Backfill source and deterministic mapping rule.
- Required indexes and test cases.

## First-tenant backfill invariant

All existing real business data must be assigned to the first tenant without changing existing identifiers, posted financial data, audit evidence, ownership/occupancy history or source provenance. Any ambiguous/orphan row blocks enforcement and must be resolved through an explicit reviewed mapping; never silently discard it.


## Billing and payment ownership update — 2026-11-23

| Table | Ownership class | Ownership path | Isolation / access rule |
|---|---|---|---|
| `ManualPayments` | Tenant-owned | `TenantId` plus composite `(SubscriptionId,TenantId)` FK | Tenant Owner/BillingManager can submit; only platform SuperAdmin can approve/reject. Amount/currency are server-derived from the subscription plan and snapshotted. One pending payment per subscription and unique tenant/external reference are enforced. |
| `PaymentProofs` | Tenant-owned child / private file metadata | `PaymentId` → `ManualPayments.TenantId`; uploader via `UploadedByAccountId` | Private binary stored outside web root; generated storage key, content signature, length and SHA-256 recorded. One proof per payment. Download checks active tenant membership and Owner/BillingManager role, or platform SuperAdmin. |
| `TenantBilling` authentication context | Tenant membership-owned | `TenantId` + `AccountId` + exact membership role | Separate from Building/Apartment role scopes; active membership required; no client-supplied tenant identifier; session revalidated and MFA enforced. |

Storage caveats: proof binaries currently use local private filesystem storage under `App_Data/Private/PaymentProofs`; hosting-provider writable path, ACLs, backup, retention, malware scanning and encryption-at-rest remain deployment controls to complete. These rows and binaries are not seeded in QA.


Provisioning membership derivation: only when a platform SuperAdmin explicitly selects existing buildings for a new tenant, active `admin` / `building-admin` role assignments in those buildings produce tenant `Administrator` memberships, and active `resident` assignments with a matching current apartment occupancy produce tenant `Viewer` memberships. The same account receives one tenant membership (Administrator takes precedence over Viewer) while all original building/apartment assignments remain unchanged. The Owner is explicitly selected and receives Owner membership. No global user or building backfill is performed.
