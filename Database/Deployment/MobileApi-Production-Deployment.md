# Mobile API production configuration

The mobile API is hosted by the existing BuildingManagement MVC website under `/api/v1/mobile/*`. It uses the existing application SQL database and the existing account, tenant, password-hash, encryption, MFA and audit services.

## Required application settings (Monster ASP.NET environment variables / app configuration)

- `Jwt__SigningKey`: a new cryptographically random secret of at least 32 UTF-8 bytes. Generate a different value for production; never reuse the local User Secrets key and never commit the value.
- `MobileApi__WebBaseUrl`: `https://building-management.runasp.net`
- `MobileApi__Issuer`: `BuildingManagement.Mobile.Api`
- `MobileApi__Audience`: `BuildingManagement.Mobile`
- `MobileApi__AccessTokenMinutes`: `10`
- `MobileApi__RefreshTokenDays`: `30`

The existing `Encryption__SecretKey` must remain the current production encryption key. Do not rotate it as part of this mobile deployment.

## Database deployment

1. Back up the production database.
2. Review and execute `Database/Deployment/20261127_AddMobileApiSessions.sql` against the existing production application database.
3. Verify `dbo.MobileRefreshSessions` and `dbo.MobileMfaChallenges` and their indexes exist.
4. Deploy the MVC publish output targeting .NET 10.
5. Verify `GET /api/v1/mobile/info` returns HTTP 200 and protected `GET /api/v1/mobile/me` returns HTTP 401 without a bearer token.

The SQL script is additive and idempotent. It creates only the two mobile-authentication tables and does not alter resident, building, subscription, payment, or other application records. It has been applied only to `BM_QA_MFA_20261121` in local QA. Production has not been changed.

## Authentication behavior

The MVC cookie scheme remains the default for website pages. Mobile endpoints explicitly use the named `MobileBearer` JWT scheme; the API registration does not replace the website's cookie authentication default.
