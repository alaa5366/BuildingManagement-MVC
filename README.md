# Building Management

Multi-tenant residential building management platform: an ASP.NET Core MVC web application, a native .NET MAUI mobile app and a shared SQL Server database.

The interface is fully localized in Arabic, English, French and German (RTL/LTR).

## What it covers

- **Buildings and residents**: buildings, floors, apartments, occupancy, resident accounts and PIN enrollment.
- **Identity and governance**: canonical people/accounts, scoped roles, apartment and building scopes, MFA for administrators, impersonation with audit.
- **Finance**: apartment wallets, deposits, a double-entry ledger, expenses, revenues, invoices (PDF) and reports.
- **Operations**: maintenance requests, polls and voting, in-app notifications, WhatsApp templates, presence.
- **Access**: QR-based resident and visitor access, DVR/camera management and live HLS streaming.
- **SaaS platform**: tenants, subscription plans, trials, licenses, manual payment review, demo requests, tenant suspension.
- **Administration**: encrypted scheduled backups, backup restore, Excel building import, JSON/Excel export, audit and application logs.
- **Mobile**: MAUI app for Android (and iOS) that talks to the JWT-protected mobile API.

## Repository layout

| Path | Content |
|---|---|
| `Program.cs`, `Startup/` | Web composition root and startup configuration |
| `Controllers/`, `Views/`, `Models/` | MVC web application |
| `Services/` | Application services, grouped by feature (`Identity`, `Finance`, `Tenancy`, `Buildings`, `Qr`, ...) |
| `Data/`, `Migrations/` | EF Core model, stores and migrations |
| `src/BuildingManagement.Mobile*` | MAUI app, API host, application layer and contracts |
| `Tests/BuildingManagement.Tests` | Web unit, integration and SQL Server tests |
| `Tests/BuildingManagement.Mobile.Tests` | Mobile application tests |
| `Tests/JavaScript` | jsdom dispatcher tests and Playwright browser smoke tests |
| `docs/` | Articles, wiki, architecture and archived review reports |
| `scripts/` | Operational and deployment scripts |

## Prerequisites

- .NET SDK 10 or newer (`global.json` pins 10 with major-version roll-forward).
- SQL Server (local instance or LocalDB).
- Node.js 22+ (only for the JavaScript tests).
- Optional: .NET MAUI Android/iOS workloads for the mobile app.

## Configuration

Secrets are never stored in the repository. Use user secrets in Development or environment variables elsewhere:

```
ConnectionStrings:Default
Encryption:SecretKey
Qr:SecretKey
Excel:SecretKey
Jwt:SigningKey
Cloudinary:CloudName / ApiKey / ApiSecret
Auth:SuperAdminEmails
DataProtection:KeysPath   (optional, recommended in production)
```

`appsettings.json` contains placeholders only; the application refuses to start when a required secret is missing.

## Database

```
dotnet tool restore
dotnet ef database update --connection "<SQL Server connection string>"
```

The application does not create or migrate the schema at startup.

## Run

```
dotnet run --project src\BuildingManagement.Web\BuildingManagementMVC.csproj
```

## Tests

```
# Web unit + SQL Server integration tests (set BM_SQLSERVER_TEST_CONNECTION to an approved test database)
dotnet test Tests/BuildingManagement.Tests

# Mobile application tests
dotnet test Tests/BuildingManagement.Mobile.Tests

# JavaScript dispatcher tests
cd Tests/JavaScript
npm install
npm test

# Browser smoke tests (needs a running app; see docs/articles/testing.md)
npm run test:e2e
```

## Continuous integration

GitHub Actions workflows in `.github/workflows` build and test the solution, run SQL Server and browser tests, deploy the web app, and build/release the Android app.

## Documentation

- [Documentation index](docs/index.md)
- [User handbook](docs/articles/user-handbook.md)
- [Technical reference](docs/articles/technical-reference.md)
- [Architecture](docs/articles/architecture.md)
- [Security](docs/articles/security.md)
- [Testing](docs/articles/testing.md)

## Security

Please report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).

## License

Proprietary. All rights reserved. See [LICENSE](LICENSE). Third-party components keep their own licenses
(see [third-party notices](docs/third-party-notices.md)).
