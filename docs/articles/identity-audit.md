# Identity audit

Scope: how one person with several roles and several building scopes gets exactly the permissions
of the selected context - and never more. Static review of the session, authorization and
impersonation boundaries, backed by the test suite.

## The boundary in one picture

1. **Sign-in** verifies credentials against the canonical target identity and resolves the selected
   role/scope (`IdentityAccountAuthenticationService`, `AccountController`).
2. **Every request** is revalidated against the database by `SessionRevalidator`: account status,
   security stamp, active role assignment, tenant membership, active occupancy (residents) and
   two-factor state.
3. **Permissions** are recomputed from the database on each validation for administrators: the base
   role permissions are **intersected across every claimed building**, with per-building overrides
   applied inside each intersection - a permission held in building A never leaks into building B.
4. **Controllers** additionally scope every query by the `buildingId`/`apartmentId` claims.
5. **Impersonation** is revalidated against the canonical account of the initiating actor, and an
   admin actor's captured permission list must equal the freshly computed one.

## Verified positives

- Legacy cookies are rejected without querying the retired `Users`/`Residents` tables
  (`SessionRevalidator.ValidateAsync`).
- A resident session is rejected when the account also holds a `superadmin`/`tenantbilling`
  assignment (`SessionRevalidator.cs`, resident branch).
- SuperAdmin sessions are re-checked against the allow-list, the normalized e-mail and a
  platform-scoped role assignment.
- Tenant scope is rechecked per claimed building; a legacy cookie without a tenant claim is
  revoked as soon as one of its buildings gets a tenant.
- Impersonation cannot escalate: the actor's permissions are captured in the cookie and compared
  against the live ones; any mismatch rejects the session.
- Two-factor state is checked on every boundary when the account enabled it.
- Test evidence: `SessionRevalidatorRoleRoutingTests`, `SessionRevalidatorCacheInvalidationTests`,
  `ImpersonatedSessionValidationTests`, `TenantSessionRevalidationTests`,
  `IdentityAccountAuthenticationServiceTests`, `AuthorizationEvaluatorTests`,
  `ServiceAreaBoundaryTests` and the mobile endpoint sweep.

## Findings

| ID | Severity | Finding | Evidence | Recommendation |
|---|---|---|---|---|
| I1 | Low | The permission-version invalidations live in an in-process dictionary. With several application instances, an invalidation on one instance is not seen by another until its cache entry expires. | `SessionRevalidator._permissionVersions` (ConcurrentDictionary) | Fine on a single instance (current hosting). For scale-out, back the version with the database or a distributed cache. |
| I2 | Low | Controller-level building scoping is the last line of defense for administrators who manage several buildings, and it is per-controller convention rather than an enforced rule. | e.g. `AdminAptsController.BuildingId`, `DvrsController.CanManageAsync` | Add a source-rule test that every action receiving a building/apartment id compares it with the claim (a follow-up to `ControllerAuthorizationTests`). |
| I3 | Info | SuperAdmin two-factor is enforced only when the account enabled it (`SessionRevalidator`), while MFA-required permissions are denied for superadmins without enrollment (`AuthorizationEvaluator`). The two policies are consistent but implemented in two places. | `SessionRevalidator.cs:101-105`, `AuthorizationEvaluator.cs:160-171` | Keep both, but document the policy centrally. |
| I4 | Info | Impersonation caches a rejected decision for 30 seconds; a legitimately fixed session may retry after that window. | `SessionRevalidator.ImpersonationCacheFor` | None - the fail-closed behavior is correct. |

## Not audited here

- Real-world credential stuffing and rate limiting (covered by `LoginThrottle` tests and the rate-limiter policies).
- Data-protection key rotation (see the runbook).
