# BuildingManagement Mobile

This directory contains the new mobile product and its independently hosted API.

## Projects

- `BuildingManagement.Mobile` — one .NET MAUI client for Android and iOS.
- `BuildingManagement.Mobile.Api` — ASP.NET Core 10 REST API host (`/api/v1/mobile`).
- `BuildingManagement.Mobile.Contracts` — versioned request/response DTOs.
- `BuildingManagement.Mobile.Application` — adapter to the canonical BuildingManagement identity service.
- `BuildingManagement.Mobile.slnx` — mobile-only solution; the existing MVC solution remains separate.

## Implemented vertical slice

- Health/liveness and readiness endpoints.
- Resident phone/PIN authentication through the existing `IdentityAccountAuthenticationService`.
- Building-admin phone/PIN authentication through the same canonical service.
- Explicit selection when an identity has multiple authorized building/apartment contexts.
- Signed short-lived JWT access tokens.
- Optional building-administrator MFA challenge when the account has MFA enabled, verified through the existing `TwoFactorService` (TOTP or one-time recovery code), with five-minute device-bound challenges and a five-attempt limit. Admin accounts without optional MFA continue without a forced setup prompt.
- SuperAdmin login uses a mandatory MFA challenge; access is denied until an authenticator is enrolled. Successful verification is stamped into the access token and preserved through refresh rotation.
- Opaque refresh tokens stored only as SHA-256 hashes, bound to a device identifier, rotated on use, replay-detected, and revalidated against the existing account security stamp and role/scope authorization service.
- Current-user profile endpoint.
- Resident and building-admin notification inbox with paging, unread counts, and mark-as-read actions; each request revalidates the current tenant/role context and checks the existing permission evaluator.
- Building administrators can publish in-app announcements to all active apartments in their selected building; closed and disabled apartments are excluded, and each recipient has an independent read receipt.
- Resident apartment-scoped maintenance requests plus building-wide notices; residents can submit requests, and building administrators can update status with a recorded audit trail. All operations validate the current context, subscription feature and maintenance.manage permission.
- Permission-checked SuperAdmin platform overview with tenant and subscription counts.
- Resident wallet balance and posted ledger transaction history; residents can submit idempotent pending deposits and issue immutable apartment-scoped invoices. Building administrators receive a permission-checked wallet summary and can review/confirm deposits through the canonical ledger workflow. Mobile financial endpoints derive apartment/building scope from the authenticated context.
- MAUI sign-in, multi-context selection, role-aware home page, notification inbox, API URL configuration, and secure token storage.
- Arabic-first RTL layout; culture contract supports Arabic, English, French and German.

## Configuration (never commit secrets)

Set these values through environment variables, user-secrets, or the hosting secret store:

- `ConnectionStrings__BuildingManagement` — connection to the existing BuildingManagement data store.
- `ConnectionStrings__MobileSessions` — connection to a dedicated mobile-auth database. Apply `mobile-refresh-sessions.sql` to this database before enabling login/refresh.
- `Jwt__SigningKey` — random secret of at least 32 UTF-8 bytes; use a different key per environment.
- `Encryption__SecretKey` — the same existing BuildingManagement encryption key, required to verify enrolled administrator TOTP secrets. Store it only in the hosting secret store; never generate a different production value.
- `MobileApi__CorsOrigins__0` etc. only when browser-based clients need CORS.

For local development, configure secrets with `dotnet user-secrets set ... --project BuildingManagement.Mobile.Api/BuildingManagement.Mobile.Api.csproj`. The `Encryption:SecretKey` value must be copied from the MVC application's existing local secret store; the mobile API must use the same value to decrypt existing MFA seeds. Never print or commit this value. A dedicated local `BuildingManagement_MobileSessions_Dev` database is already created on the paired workstation and contains the API-owned refresh/MFA tables.

The SQL script has been applied only to the new local development database `BuildingManagement_MobileSessions_Dev`; it has not been applied to production or to the existing BuildingManagement data database. Do not point the API at production until the separate mobile-auth database, backups, firewall rules, TLS, monitoring, and deployment plan have been reviewed.

## Build on the paired Windows workstation

The `src/global.json` pins SDK `10.0.404` for mobile projects only. Android build requires the installed Temurin JDK 17 and Android SDK. The paired workstation currently has these under `%LOCALAPPDATA%`; if MSBuild does not discover them automatically, pass:

```powershell
$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
$jdk = Join-Path $env:LOCALAPPDATA 'Programs\Temurin17\jdk-17.0.21.1+2'
dotnet build .\BuildingManagement.Mobile\BuildingManagement.Mobile.csproj -f net10.0-android -p:AndroidSdkDirectory=$sdk -p:JavaSdkDirectory=$jdk
```

Build iOS on a Mac with Xcode and the matching .NET 10 iOS workload. The Windows workstation cannot sign or produce the final iOS store archive.

## Tests

```powershell
# Unit tests (SQL integration tests return early unless the isolated DB connection is supplied)
dotnet test ..\Tests\BuildingManagement.Mobile.Tests\BuildingManagement.Mobile.Tests.csproj

# Run the SQL refresh/MFA integration tests against the local development database
$env:BM_MOBILE_SESSIONS_TEST_CONNECTION = 'Server=(localdb)\MSSQLLocalDB;Database=BuildingManagement_MobileSessions_Dev;Trusted_Connection=True;TrustServerCertificate=True'
dotnet test ..\Tests\BuildingManagement.Mobile.Tests\BuildingManagement.Mobile.Tests.csproj
```

## Security and release gates

- The API does not trust client-supplied tenant identifiers; it resolves tenant context after canonical identity authentication.
- SuperAdmin mobile login requires an enrolled authenticator and a successful MFA challenge. The current SuperAdmin surface is limited to the protected overview; tenant/subscription management operations remain future work.
- The current adapter references the existing MVC application assembly to reuse canonical identity and authorization behavior. It is a transitional integration boundary; extracting shared domain/authentication code into a dedicated library is a prerequisite for long-term independent versioning.
- The refresh/MFA SQL script is currently applied only to the isolated local development database. A separate QA deployment and integration tests for MFA/refresh replay, tenant isolation and permission denial are required before release.
- Announcement scheduling/attachments/explicit acknowledgements, receipt image upload, invoice PDF delivery, polls, broader admin operations, push delivery, offline sync, context switching without re-authentication, and store signing remain. This is an incremental mobile release, not a production-complete mobile product.
- No production database, production host, or store account was changed by this implementation.

## API endpoints in this slice

- `GET /health/live`
- `GET /health/ready`
- `GET /api/v1/mobile/info`
- `POST /api/v1/mobile/auth/login`
- `POST /api/v1/mobile/auth/mfa/verify` (required for SuperAdmin; required for building admins only when optional MFA is enabled)
- `POST /api/v1/mobile/auth/refresh`
- `POST /api/v1/mobile/auth/logout`
- `GET /api/v1/mobile/me` (Bearer JWT)
- `GET /api/v1/mobile/notifications?page=1&pageSize=20` (Bearer JWT; permission checked)
- `POST /api/v1/mobile/announcements` (Bearer JWT; `notification.dispatch`; sends a read-tracked message to active apartments)
- `POST /api/v1/mobile/notifications/{id}/read` (Bearer JWT; permission checked)
- GET /api/v1/mobile/maintenance?page=1&pageSize=20 (resident apartment scope and building notices; admin permission checked)
- POST /api/v1/mobile/maintenance (resident request creation; apartment scope is token-derived)
- PATCH /api/v1/mobile/maintenance/{id}/status (admin permission checked; posted-ledger protection)
- `GET /api/v1/mobile/superadmin/overview` (Bearer JWT; current SuperAdmin identity and system permission checked)
- `GET /api/v1/mobile/wallet` (Bearer JWT; resident apartment wallet or admin summary, wallet feature and permission checked)
- `POST /api/v1/mobile/deposits` (Bearer JWT; creates an idempotent pending resident deposit; does not post funds)
- `GET /api/v1/mobile/deposits/pending` (Bearer JWT; administrator pending queue scoped to the current building)
- `POST /api/v1/mobile/deposits/{id}/confirm` (Bearer JWT; requires `deposit.confirm`, MFA policy and the canonical ledger posting workflow)
- `POST /api/v1/mobile/invoices/issue` (Bearer JWT; issues/reuses an immutable invoice snapshot for the authenticated resident apartment)
