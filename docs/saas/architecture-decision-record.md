# BuildingManagement Cloud — Architecture Decision Record

**Status:** Approved architecture baseline  
**Date:** 2026-11-23  
**Hosting constraint:** MonsterASP.NET production hosting exposes one application database  
**Commercial decisions:** 14-day trial; monthly or annual subscriptions; manual payment approval

## 1. Decision

Deploy one ASP.NET Core MVC application backed by **one SQL Server database** on MonsterASP.NET. Store platform-management records and all customer business records in that same database. Separate customers logically with a mandatory tenant ownership model; do not require one database per customer and do not introduce a second production connection string.

This is a shared-database, shared-schema SaaS model:

- One deployed application.
- One production SQL Server database.
- One Tenant boundary per customer organization.
- One demo tenant with synthetic data.
- Tenant-scoped business data and platform-level subscription records.

The three additional databases mentioned by the owner are local test copies only. They are not part of the MonsterASP.NET production topology.

## 2. Existing application facts discovered from the repository

- The web project targets .NET 8 (BuildingManagementMVC.csproj).
- AppDbContext is configured through AddDbContextFactory<AppDbContext> and SQL Server.
- The current domain has canonical PersonEntity and UserAccountEntity identity records, role assignments, effective-dated apartment ownership/occupancy, and building-scoped permissions.
- BuildingEntity.Id is a string key; several child tables use composite keys containing BuildingId.
- Finance entities use building-scoped relationships and include immutable posted ledger records.
- The application also has direct SQL/data-store paths (BuildingSqlStore / BuildingSqlMapper) and singleton services. These paths must be included in the tenant-isolation review; EF Core query filters alone are not sufficient.
- There is no existing TenantId implementation on the current mainline snapshot.

## 3. Tenant ownership model

### 3.1 Tenant is an organization, not a building or a user

A tenant represents the paying customer / property-management organization. A tenant may own multiple buildings. A building belongs to exactly one tenant.

Do not reuse BuildingId as TenantId, and do not assume that one account belongs to only one tenant.

### 3.2 Identity and membership

Keep PersonEntity and UserAccountEntity as the canonical human/account identity model. Add a tenant-membership relation so one account can participate in more than one tenant where authorized.

Existing role scope remains meaningful:

- Platform SuperAdmin: platform-wide SaaS administration.
- TenantAdmin: administration limited to one tenant.
- BuildingAdmin: limited to explicitly assigned buildings within one tenant.
- Resident: limited to an effective-dated occupancy / apartment context.
- One person/account may hold more than one role and scope.

Tenant membership must not flatten or replace existing building/apartment role assignments.

### 3.3 Data ownership and query isolation

Every tenant-owned record must have a verifiable tenant ownership path. Prefer explicit TenantId on tenant root records and on high-value / independently queried records, with composite foreign keys where they prevent cross-tenant references. For dependent building records, enforce that the referenced building belongs to the same tenant.

Isolation must cover all access paths:

- EF Core reads, writes, includes, raw SQL and stored queries.
- BuildingSqlStore / BuildingSqlMapper.
- Finance, ledger, wallet, invoices and reconciliation.
- QR tokens/capabilities and generated files.
- Notifications, polls, maintenance and presence.
- Audit events and application-log correlation.
- Backups, exports, imports and restore operations.
- Background services, hosted jobs, caches and singleton services.

A global query filter is defense-in-depth, not the only authorization boundary. Tenant identity must come from trusted authenticated server context, never from an untrusted form/query/header value.

## 4. Platform entities

The initial logical platform model is:

| Entity | Purpose |
|---|---|
| TenantEntity | Customer organization, status, display name, creation metadata |
| TenantMembershipEntity | Account-to-tenant membership and tenant-level role |
| SubscriptionPlanEntity | Configurable plans and billing prices |
| PlanFeatureEntity | Configurable feature entitlements and limits |
| SubscriptionEntity | Trial/paid term, billing cycle, start/end and lifecycle state |
| LicenseEntity | Server-side license state and activation metadata |
| PaymentEntity | Manual payment request, amount, currency, reference and review state |
| PaymentProofEntity | Protected receipt metadata; file bytes stored through an approved private storage mechanism |
| TenantAuditEventEntity | Append-only platform actions affecting a tenant/license/payment |

The final names and properties are subject to the entity/schema review. Do not store secrets, signing private keys, or raw payment-card data in these records.

## 5. Trial, subscription and manual payment rules

- A trial lasts exactly 14 days from the server-recorded trial activation timestamp.
- Trial activation is idempotent; repeated requests must not restart or extend the trial.
- Monthly and annual billing cycles are supported.
- Prices, currency, limits, discounts and feature entitlements are database-configurable; no commercial price is hard-coded in controllers or views.
- Payment starts as pending review. A customer upload is evidence only; it does not activate or extend a subscription.
- Only an authorized platform SuperAdmin may approve/reject a payment.
- Payment approval, subscription activation/renewal and audit recording must be atomic.
- Subscription status and payment status are separate state machines.
- Expiration/grace/read-only policy must be configurable and must preserve customer data. No automatic deletion or destructive lockout.
- A demo tenant uses synthetic data and cannot access platform administration or real customer data.

## 6. License security

Licensing is enforced server-side on every relevant request/operation. Do not trust browser state, hidden fields, client-side JavaScript, or a user-supplied tenant identifier.

If signed license artifacts or offline validation are later introduced, use asymmetric signatures: the private signing key remains outside the application repository and outside the customer database. The current shared-hosted SaaS deployment should use authoritative server-side subscription state as the source of truth.

## 7. Migration strategy

Use an expand → backfill → validate → enforce rollout:

1. Add platform tables and nullable tenant ownership columns without changing current behavior.
2. Create the first tenant representing the existing real customer / current installation.
3. Backfill every existing building and tenant-owned record to that tenant using deterministic, reviewed mapping rules.
4. Add composite constraints/indexes only after orphan and cross-tenant checks pass.
5. Switch authenticated requests and all data-access paths to trusted tenant context.
6. Enforce non-null ownership only after coverage and regression tests pass.

Never infer tenant ownership from a phone number, display name, or current user's role. Preserve all financial/audit provenance and existing identifiers.

## 8. Deployment constraints

- Production remains one database on MonsterASP.NET.
- Do not add a second production database requirement.
- Do not execute migrations against the real production database during development.
- Validate migrations against the designated local test database(s) first.
- Keep the existing application usable until the tenant cutover is fully validated.
- Use backward-compatible, additive migrations wherever possible; prepare a tested rollback/restore procedure.

## 9. Non-goals for the first release

- Per-customer production databases.
- Automated online payment gateway.
- Customer-controlled database connection strings.
- Automatic data deletion after expiry.
- Client-side license enforcement.
- Unreviewed bulk tenant backfill or production migration.
