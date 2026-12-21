# Threat model

Scope: the Building Management web application, the mobile API and app, the SQL Server database, and their deployment.
It records what we protect, from whom, where the trust boundaries are, and which mitigations exist or are still open.
Review it whenever a new externally reachable flow or a new integration is added.

## Assets

- Resident, admin and SuperAdmin credentials (PINs, passwords, TOTP secrets, recovery codes).
- Personal data: names, phones, WhatsApp numbers, emails, photos, occupancies, audit history.
- Financial data: wallets, deposits, ledger entries, invoices, expense/revenue shares.
- Tenant and subscription data: memberships, plans, licenses, manual payments and proofs.
- Session material: authentication cookies, JWT access/refresh tokens, QR quick-login tokens, data-protection keys.
- Backups and Excel/JSON exports (encrypted archives contain everything above).
- Camera streams and DVR credentials.
- Availability of the platform for all tenants.

## Actors

- Anonymous visitor: landing page, demo request, building/apartment lookup, QR links.
- Resident: apartment-scoped access.
- Building admin: building-scoped administration, MFA required.
- Tenant billing member: subscription workspace only.
- Platform SuperAdmin: global administration, MFA required.
- Operator: deploy/restore/backup access to the host and database.
- Attacker: external, or a malicious/compromised lower-privileged user.

## Trust boundaries

1. Browser/mobile client to the ASP.NET Core host (untrusted input, cookies/JWT).
2. Web host to SQL Server (application credentials; tenant filters are application-enforced).
3. Web host to the file system (backups, data-protection keys, logs) and to outbound services (Cloudinary, WhatsApp, MediaMTX).
4. Mobile client to the mobile API (JWT, device and refresh sessions).
 Residents and admins sit on the same boundary but with different authorization scopes.

## STRIDE summary

| Category | Example scenario | Mitigations | Status |
|---|---|---|---|
| Spoofing | Stolen PIN or cookie replay | BCrypt verifiers, throttling, cookie `HttpOnly`/`Secure`/`SameSite=Lax`, session revalidation against the database, MFA for administrators | Covered |
| Tampering | Client changes `tenantId`, `buildingId`, `aptId` | Server derives scope from claims/DB, never trusts client scope; authorization re-checked per request | Covered |
| Repudiation | Admin denies closing an apartment or extending a subscription | Append-only audit log (`IAuditLogger`) and tenant audit events | Covered |
| Information disclosure | One tenant reads another tenant's residents or wallet | Tenant and building scoping in queries plus SQL Server integration tests for isolation | Covered (tested) |
| | XSS reads the session | Razor encoding, no inline event handlers, CSP nonce, HTML sanitizer for translations | Covered; `style-src-attr`/`img-src https:` remain |
| | Backup or export leaks | Encrypted backups, restore path validation, private proof storage | Covered |
| Denial of service | Credential stuffing or login flooding | Fixed-window rate limits per IP, account/IP lockout, request-size limits | Partial: counters are in-process |
| Elevation of privilege | Resident calls an admin action | `[Authorize]` + permissions + scoped role checks; `ControllerAuthorizationTests` enforce attributes | Covered |
| | SuperAdmin bootstrap abused | Bootstrap restricted to the RestoreTest database and environment-provided credentials | Covered |
| | Malicious uploaded file | Extension and magic-byte checks, size limits, private storage | Covered |

## Specific abuse cases and controls

- **Credential stuffing**: rate limit on sign-in, lockout after repeated failures, identical error messages for unknown account/wrong credential, dummy hash for unknown accounts.
- **Phishing of one-time links**: quick-login and set-PIN tokens are AES-GCM sealed, purpose-bound, single-use, expiring; recovery QR links are short-lived and audited.
- **Impersonation misuse**: impersonation is audited, blocked for sensitive actions, and marked by the `impersonated` claim.
- **Restore as an attack**: the archive must match a preview session, is digest-checked, validated for duplicate/path-bearing entries, size-bounded and applied in a single transaction.
- **Tenant boundary bypass**: every SaaS query filters by tenant; buildings carry `TenantId`; memberships and licenses are revalidated at sign-in.
- **CSRF**: global anti-forgery validation on POSTs plus `ValidateAntiForgeryToken` where forms bypass it.
- **Injection**: EF Core parameterized queries; raw SQL is limited to controlled schema operations.
- **SSRF**: outbound URLs are configuration-bounded (`Proxy:KnownProxies`, MediaMTX base URL validated, no loopback outside Development).
- **Secret exposure**: no secrets in the repository; placeholders in `appsettings.json`; startup fails without real values; data-protection keys encrypted.

## Residual risks (accepted or open)

1. `style-src-attr 'unsafe-inline'` and `img-src https:` in the CSP (inline style attributes and free-form profile photo URLs).
2. In-memory cache, session, rate-limit and throttle state: single-server deployment only (see `security.md`).
3. Availability of the MediaMTX/Cloudinary/WhatsApp third parties.
4. Deployment over FTP: rely on HTTPS transport and account hygiene; consider an alternative with atomic releases.
5. Availability of SQL Server backups and the restore drill.

## Assumptions

- The host, SQL Server and the deployment account are operated by the owner and not shared with untrusted parties.
- HTTPS terminates at the host or a trusted reverse proxy listed in `Proxy:KnownProxies`.
- Administrators keep their MFA devices secure.

## Review cadence

- Re-review after any new integration, endpoint, authentication change or tenant-model change.
- Run the SQL Server integration tests and the browser smoke tests before each release.
