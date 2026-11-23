# SaaS Data Ownership Inventory — Repository Evidence (2026-11-23)

## Scope and confidence

This report extends the initial inventory using the current `AppDbContext`, the four extracted model-configuration classes, repository-wide C# searches, and checked-in migration/SQL artifacts. It is a **repository-level classification**, not yet a production-data census. No runtime code, schema, records, secrets, or database connections were changed during this review.

Classification meanings:
- **Platform-global**: shared platform configuration/catalog or canonical identity; not automatically tenant-filtered.
- **Tenant-owned**: direct TenantId ownership is present in the SaaS foundation.
- **Building-owned / apartment-owned**: ownership must be derived through the building root until a reviewed TenantId path is implemented.
- **Account-owned**: canonical account/person data shared across tenant memberships.
- **Operational / derived**: runtime evidence, view, job or artifact whose tenant ownership depends on the initiating business operation.
- **Unresolved**: schema/model or ownership evidence is incomplete; do not enforce a guessed rule.

## EF Core model inventory

The current `AppDbContext` exposes the following model sets. Table names below are from the current explicit `ToTable` mappings or the corresponding entity/configuration names; the wallet movements object is a view.

| Table / object | Model set / domain | Classification | Ownership path / notes |
|---|---|---|---|
| Buildings | Buildings | Building root; tenant-owned target | **No TenantId today**. This is the intended tenant boundary root. Preserve existing string Id. |
| BuildingSettings | BuildingSettings | Building-owned | BuildingId PK/FK to Buildings. |
| Floors | Floors | Building-owned | Composite (BuildingId, Id); retain composite key. |
| Apartments | Apartments | Building-owned + apartment scope | Composite (BuildingId, Id); Floor FK includes BuildingId. |
| FinancialCategories | FinancialCategories | Building-owned | Composite key includes BuildingId. |
| SavedWhatsAppTemplates | SavedWhatsAppTemplates | Building-owned | BuildingId; verify all template reads/writes. |
| PollDefinitions | PollDefinitions | Building-owned | Composite (BuildingId, Id). |
| PollChoiceOptions | PollChoiceOptions | Building-owned | Composite FK to PollDefinitions (BuildingId, PollId). |
| PollVotingPolicies | PollVotingPolicies | Building-owned | Poll/Building relationship; inspect every query and migration FK. |
| PollEligibility | PollEligibility | Building-owned / capability data | Token/eligibility lifecycle; verify issuing poll/building. |
| PollBallots | PollBallots | Building-owned / sensitive | Must be scoped through poll and building; privacy-sensitive. |
| PollLifecycleEvents | PollLifecycleEvents | Building-owned / audit | Append/history ownership follows poll. |
| MaintenanceRequests | MaintenanceRequests | Building-owned | Root request must resolve to one Building. |
| MaintenanceAssignments | MaintenanceAssignments | Building-owned | Child of maintenance request. |
| MaintenanceComments | MaintenanceComments | Building-owned | Child of maintenance request; attachments/content access needs tenant boundary. |
| MaintenanceAttachments | MaintenanceAttachments | Building-owned + file-backed | DB row and physical/object storage path both require the same authorization. |
| MaintenanceStatusEvents | MaintenanceStatusEvents | Building-owned / audit | Child of request; preserve history. |
| MaintenanceLedgerLinks | MaintenanceLedgerLinks | Building-owned / financial link | Must validate both maintenance and ledger belong to same building. |
| QrCapabilities | QrCapabilities | Building-owned / security capability | Resolve through target building/resource; token itself is not authority to cross tenant. |
| QrCapabilityUses | QrCapabilityUses | Building-owned / security evidence | Ownership follows capability; retain append-only evidence. |
| GlobalApplicationSettings | GlobalApplicationSettings | Platform-global (provisional) | Explicitly named global; verify whether any setting is customer-configurable before classifying final. |
| ProtectedIntegrationSecrets | ProtectedIntegrationSecrets | Unresolved, likely tenant/building-scoped | Secret references must be scoped to owning integration/customer; never expose values in logs. |
| vw_ApartmentWalletMovements | ApartmentWalletMovements | Derived / building-owned view | No EF key; underlying SQL view definition and every consumer need review. |
| PresenceSessions | PresenceSessions | Operational / tenant + account | Nullable AccountId, BuildingId, ApartmentId; scope from validated session target. |
| PresenceHeartbeats | PresenceHeartbeats | Operational / derived | Resolve to PresenceSession; never query globally for tenant-visible status. |
| AuditEvents | AuditEvents | Platform or tenant audit; unresolved per event | Nullable BuildingId; platform-level events must remain distinct from tenant business events. |
| BackupJobs | BackupJobs | Operational / tenant or platform | Current backup workflow has global assumptions; redesign job ownership before customer backups. |
| BackupArtifacts | BackupArtifacts | Operational / tenant or platform + file | DB metadata and artifact path/download authorization must be tenant-bound. |
| BackupRetentionEvents | BackupRetentionEvents | Operational / tenant or platform audit | Ownership follows backup artifact/job. |
| RestoreOperations | RestoreOperations | Operational / tenant or platform | Restore is privileged and potentially destructive; explicit tenant + target DB validation required. |
| BackupScheduleConfigurations | BackupScheduleConfigurations | Operational / tenant or platform | Existing scheduler is global; per-tenant scheduling must be explicit and isolated. |
| MediaCredentialReferences | MediaCredentialReferences | Building-owned / tenant-owned target | Must trace device/building ownership; encrypted credential reference is still sensitive. |
| MediaProvisioningOperations | MediaProvisioningOperations | Building-owned / operational | Ownership follows target media device/building. |
| MediaAccessSessions | MediaAccessSessions | Building-owned / operational security | Must validate session target on every playback/access request. |
| MediaDevices | MediaDevices | Building-owned | Device must resolve to a building and then tenant. |
| MediaDeviceChannels | MediaDeviceChannels | Building-owned | Child of MediaDevices; preserve parent scope. |
| NotificationMessages | NotificationMessages | Tenant/building-owned; unresolved per audience | Message may be platform-wide or tenant/building-specific; model needs explicit audience scope. |
| NotificationRecipients | NotificationRecipients | Account + tenant/building scoped | Recipient membership and message scope must agree. |
| NotificationDeliveries | NotificationDeliveries | Account + tenant/building scoped | Child of recipient; no cross-tenant delivery. |
| NotificationReadStates | NotificationReadStates | Account + tenant/building scoped | User-visible read state must be isolated by recipient/message. |
| NotificationPreferences | NotificationPreferences | Account-owned or tenant/account-owned | Decide global account defaults vs per-tenant preference; do not assume one. |
| Persons | Persons | Platform identity | Canonical person may participate in multiple tenants; never duplicate per tenant as a shortcut. |
| UserAccounts | UserAccounts | Platform identity | Canonical account shared across tenant memberships. |
| UserPreferences | UserPreferences | Account-owned (provisional) | Confirm whether preferences are global or tenant-context-specific. |
| UserCredentials | UserCredentials | Account-owned | Authentication credentials are canonical, not tenant-specific. |
| UserTwoFactorSettings | UserTwoFactorSettings | Account-owned | MFA settings belong to canonical account. |
| UserRecoveryCodes | UserRecoveryCodes | Account-owned | Recovery material belongs to canonical account. |
| RoleDefinitions | RoleDefinitions | Platform-global catalog (provisional) | Platform role catalog; distinguish Platform SuperAdmin from tenant roles. |
| RolePermissions | RolePermissions | Platform-global catalog (provisional) | Role permission definitions; avoid tenant filters unless model changes. |
| UserRoleAssignments | UserRoleAssignments | Scoped assignment; unresolved mixed scope | Account + role + optional building/apartment scope. Preserve multi-role, multi-building and resident/admin combinations. |
| ApartmentOwnerships | ApartmentOwnerships | Building/apartment-owned + person | Composite building/apartment relationship; person remains canonical. |
| ApartmentOccupancies | ApartmentOccupancies | Building/apartment-owned + person | Preserve occupancy history and date boundaries. |
| ApartmentAccessGrants | ApartmentAccessGrants | Building/apartment-owned + person | Access grant must resolve through apartment/building. |
| AccountPermissionOverrides | AccountPermissionOverrides | Account + scoped authorization | Inspect scope columns and effective permission resolution. |
| LegacyIdentityMap | LegacyIdentityMap | Platform migration/provenance | Legacy mapping is not tenant ownership; preserve source mapping. |
| PersonPhoneChangeRequests | PersonPhoneChangeRequests | Account/person-owned workflow | Verify request visibility and approver scope. |
| FinancialPeriods | FinancialPeriods | Building-owned | BuildingId root; accounting period must not be shared across tenants. |
| PaymentDeposits | PaymentDeposits | Building/apartment-owned financial | Preserve immutable source/provenance and posted/cancelled state. |
| LedgerTransactions | LedgerTransactions | Building-owned financial | Preserve posted transaction immutability and reversal semantics. |
| LedgerEntries | LedgerEntries | Building/apartment-owned financial | Immutable; tenant scope must be enforced through transaction/building. |
| FinancialSourceLinks | FinancialSourceLinks | Building-owned financial provenance | Must resolve to source transaction/building; preserve fingerprints. |
| FinancialAllocationBatches | FinancialAllocationBatches | Building-owned financial | Parent building/period; preserve batch history. |
| FinancialAllocationLines | FinancialAllocationLines | Building/apartment-owned financial | Child of allocation batch; same-tenant/building validation. |
| FinancialReconciliationRuns | FinancialReconciliationRuns | Building-owned financial | Run scope must be a single building/period. |
| FinancialReconciliationDifferences | FinancialReconciliationDifferences | Derived financial evidence | Nullable BuildingId observed; unresolved rows need explicit mapping, never silently discard. |
| InvoiceIssues | InvoiceIssues | Building/apartment-owned financial | Immutable issued invoice snapshot; tenant scope follows building. |
| Languages | Languages | Platform-global | Culture catalog. |
| TranslationEntries | TranslationEntries | Platform-global | Shared translation key catalog. |
| TranslationValues | TranslationValues | Platform-global | Shared localized values. |
| Tenants | Tenants | Platform-global tenant registry | SaaS customer root. |
| TenantMemberships | TenantMemberships | Tenant-owned + account reference | TenantId + AccountId unique; membership status/role must be validated at authentication/context selection. |
| SubscriptionPlans | SubscriptionPlans | Platform-global commercial catalog | Plans are platform-defined, not tenant-owned. |
| PlanFeatures | PlanFeatures | Platform-global commercial catalog | Child of plan. |
| Subscriptions | Subscriptions | Tenant-owned | TenantId; enforce one open subscription per tenant. |
| Licenses | Licenses | Tenant-owned | TenantId + SubscriptionId composite relationship. |
| ManualPayments | ManualPayments | Tenant-owned financial evidence | TenantId + SubscriptionId; approval and activation must be atomic. |
| PaymentProofs | PaymentProofs | Tenant-owned + file-backed | Tenant/payment ownership and file storage authorization both required. |
| TenantAuditEvents | Tenant-owned append-only audit | TenantId | Application SaveChanges guard prevents update/delete; also review direct SQL/admin paths. |

### Model caveats

1. The EF model contains legacy/current-generation concepts in separate source files. The active DbSets and mappings above are the current model contract; old entity classes and older schema artifacts are **not** proof that a table is currently mapped.
2. The repository contains migration SQL for additional objects not exposed as current DbSets, including (among others) `OutboxMessages`, `InboxMessages`, `ImportBatches`, `ImportRows`, `ExportJobs`, `DocumentAssets`, `DocumentAccessGrants`, `FileProcessingJobs`, `GuestAccessSessions`, `LegacyOperationalRecords`, and `LegacyDataMigrationMap`. These require an explicit current-database/schema reconciliation: determine whether they still exist, are used by deployed code, or are historical migration residue. Do not omit them from tenant threat modeling merely because no DbSet is visible.
3. Older SQL snapshots contain legacy names such as `Users`, `Residents`, `Deposits`, `AuditLog`, `QrTokens`, and `ScheduledBackupSettings`. Treat these as legacy schema evidence, not as current EF table names. Reconcile against the actual QA database schemas before any data migration.
4. `ExpenseEntity`, `RevenueEntity`, `MonthlyApartmentShareEntity`, `DepositEntity`, `WalletAdjustmentEntity`, `AuditLogEntity`, `NotificationEntity`, `PollVoteEntity`, `MaintenanceRecordEntity`, `QrTokenEntity`, `PresenceEntity`, `GlobalSettingsEntity`, `ScheduledBackupSettingsEntity`, `BackupHistoryEntity`, `SyncPendingChangeEntity`, `DvrEntity`, `CameraEntity`, and `ResidentEntity` appear in legacy entity source. They are not listed as active DbSets in the current `AppDbContext` output reviewed here. Confirm whether they are intentionally retired, used by raw SQL/serialization, or retained solely for migration compatibility.

## Direct access and non-EF paths confirmed

| Path | Evidence found | SaaS isolation requirement |
|---|---|---|
| `Data/BuildingSqlStore.cs` + `Data/BuildingSqlMapper.cs` | Custom SQL-backed building store; uses DbContextFactory and direct data mapping | Every operation must require trusted tenant/building context; do not rely on EF filters. |
| `Services/AuditLogger.cs` | `FromSqlRaw` query path | Bind tenant/building predicate explicitly; keep platform audit separately accessible to Platform SuperAdmin. |
| `Services/ResidentsService.cs` | Two `ExecuteSqlRawAsync` call sites | Review SQL text and caller authorization; validate source and target rows share tenant/building. |
| `Services/BackupService.cs` | Static `RestoreSessions` dictionary; backup entity/type registry; writes temporary ZIP bytes | Restore session must bind tenant, actor, target and expiry; avoid cross-tenant/global restore. |
| `Services/ScheduledBackupService.cs` | Shared backup directory, enumerates ZIP files, writes protected backup artifacts | Use tenant-scoped artifact paths and metadata; prevent path traversal and cross-tenant enumeration. |
| `Services/BackupScheduler.cs` | Hosted `BackgroundService` | Scheduler must enumerate explicit tenant schedules with isolated scopes and per-tenant failure handling. |
| `Program.cs` | Service registrations include Singleton services; global startup directories/DataProtection | Review singleton-to-scoped dependencies before introducing tenant context. |
| `Services/LanguageAdministrationService.cs` | Static runtime dictionaries and file reads | Currently global language cache; retain global semantics unless per-tenant translations are intentionally introduced. |
| `Data/KeyedLock.cs` | Static concurrent lock dictionary | Include tenant identity in lock keys wherever resource IDs are not globally unique; bound/clean lock lifecycle. |
| `Services/SessionRevalidator.cs` | Session/impersonation cache and canonical identity validation | Add selected-tenant membership/status revalidation without weakening existing building/apartment and SuperAdmin checks. |

Repository search identified no direct `SqlConnection`, `SqlCommand`, Dapper or `IDbConnection` usage in the C# source searched; this is not proof that runtime access is exclusively EF because custom SQL store and raw EF SQL paths are present.

## File, media, QR, and background-work boundaries

- Maintenance attachments and SaaS payment proofs are file-backed security boundaries: database ownership metadata and physical/object path must be authorized together.
- Backup artifacts are shared-folder oriented in the current scheduler; a database row alone is not sufficient protection for a download.
- Media devices, credential references, provisioning and access sessions must resolve through the owning building before issuing playback/access credentials.
- QR capabilities and their uses are capability-bearing records; validate target resource ownership on every use, not only at token creation.
- Presence and notification records are account-related and may have multiple tenant contexts; require explicit tenant/audience scope rather than inferring one tenant from AccountId.
- Background jobs must not infer tenant from ambient HTTP/session state. Each job payload/schedule must carry a validated tenant/resource key and re-check ownership at execution time.
- Static caches and locks must be reviewed for cross-tenant key collisions and data leakage before multi-tenant traffic is enabled.

## Current completion status

| Workstream | Status | Gate before enforcement |
|---|---|---|
| Current EF DbSet/table inventory | Repository pass completed; runtime DB reconciliation pending | Compare active EF model to each of the three QA DB catalogs and migration history. |
| Building root and composite child keys | Ownership path identified; no TenantId on BuildingEntity | Design additive nullable TenantId + unique/composite FK strategy; do not backfill until mapping review. |
| Identity and membership | Canonical account/person and TenantMembership model identified | Implement explicit tenant selection and membership/status revalidation; preserve multi-role/building/apartment scopes. |
| Finance | Domain tables classified; nullable/unresolved records remain | Produce row-level orphan/cross-building audit and immutable financial preservation tests. |
| Raw SQL/custom store | Entry points identified | Review each SQL predicate and mutation target; add explicit trusted tenant boundary. |
| Backup/restore | Global/shared assumptions confirmed | Design tenant-aware backup format, storage layout, restore authorization and safe rollback. |
| Files/media/QR | Entity families identified; physical storage and endpoint coverage incomplete | Trace every upload/read/delete/stream/export endpoint and job. |
| Legacy/migration-only objects | Extra objects identified in checked-in migrations/snapshots | Reconcile existence and active use against all QA DBs and deployed code. |

## Next safe execution sequence

1. Read-only catalog reconciliation on the three approved QA databases: tables, columns, PK/FK/indexes, views, procedures, row counts, migration history. No schema or data mutation.
2. Build an entity/table-to-entry-point map for all active controllers/services/jobs, including file endpoints and export/import paths.
3. Run read-only data integrity checks: orphan building/apartment references, cross-building composite references, missing building ownership, null/ambiguous financial scope, and platform-vs-tenant audit classification.
4. Review proposed deterministic first-tenant mapping with counts and exceptions. Ambiguous/orphan data blocks enforcement.
5. Only after the above gates: design additive Building.TenantId migration and tenant-consistent constraints, then tenant context/authentication enforcement, then service/store/raw SQL enforcement, then files/jobs/backups and adversarial isolation tests.

No Global Query Filters, tenant backfill, or runtime tenant enforcement should be introduced until steps 1–4 are reviewed and their exceptions resolved.
