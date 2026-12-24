# Production readiness audit

Scope: the delivery pipeline (GitHub Actions), hosting configuration, secret handling, backup and restore,
observability, startup failure behavior and the CI gates of the web application and the mobile releases.

This is a **static review** of the repository. No build, test or deployment was run, and GitHub repository
settings (branch protection, environments, Actions secrets) are not visible from the code, so pipeline findings
are limited to what the workflow files declare. Server-side configuration (the deployed
`appsettings.Production.json`, IIS settings, TLS certificate) can only be inferred from the deploy scripts.

## Method

Read the release and CI workflows (`.github/workflows/*`), `Program.cs` and `Startup/*`, `web.config`,
`appsettings*.json`, the backup/restore services (`Services/Backup/*`), the restore controller and the operations
runbook (`docs/articles/runbook.md`). Cross-checked the working tree against `git ls-files` and `git check-ignore`
to confirm what is and is not committed.

## Verified strengths

- **No secret is committed.** Only templates are tracked: `appsettings.json` holds `CHANGE_ME` for every secret
  (`appsettings.json:3-33`) and the mobile API template has an empty JWT key
  (`src/BuildingManagement.Mobile.Api/appsettings.json:5`). Development settings, data-protection keys, backups
  and logs are gitignored (`.gitignore:7-11,23`, confirmed with `git check-ignore`).
- **Startup fails fast on missing secrets.** `ConfigSecrets.Require` rejects empty and `CHANGE_ME` values
  (`Services/Security/ConfigSecrets.cs:13-26`) and is called for every integration secret (`Program.cs:46-57`);
  the data-protection key is required before the host is built (`Startup/DataProtectionSetup.cs:36`) and the JWT
  key must be at least 32 bytes (`Services/Mobile/MobileApiRegistration.cs:36-40`). Failures are logged as fatal
  with exit code 1 (`Program.cs:153-161`), and the schema is never created or migrated at startup
  (`Program.cs:72-74`, `README.md:64`).
- **Restore is guarded end to end.** Preview creates a single-use, 20-minute, per-user-limited session
  (`Services/Backup/BackupService.cs:28-34`, `Services/Backup/BackupService.Restore.cs:38-58,114-133`) whose archive
  digest is re-checked immediately before restore to close the TOCTOU window (`BackupService.Restore.cs:263-274`).
  The archive validator blocks zip-slip names, duplicate entries, oversized/expanded data and unknown collections
  (`Services/Backup/BackupArchiveValidator.cs:25-115`). The restore runs in one database transaction that is rolled
  back on any error (`BackupService.Restore.cs:282-384`), is audited as `critical` (`BackupService.Restore.cs:409-420`)
  and is reachable only by a SuperAdmin with antiforgery and the restore permission
  (`Controllers/BackupController.cs:24`, `Controllers/BackupController.Restore.cs:27-31,73-77`).
- **Backups are encrypted at rest and scheduled.** AES-GCM with a magic header and random nonce
  (`Services/Backup/BackupFileProtector.cs:31-34,53-70`), written encrypted by the scheduled job
  (`Services/Backup/ScheduledBackupService.cs:189-193`) with a SHA-256 recorded in the database
  (`ScheduledBackupService.cs:212`), driven by a hosted service (`Services/Backup/BackupScheduler.cs:22-59`,
  `Startup/ApplicationServices.cs:106-107`) and a bounded retention (1-30 files,
  `ScheduledBackupService.cs:322-324`).
- **Observability baseline exists.** Serilog rolling files with 14-day retention (`Startup/LoggingSetup.cs:27-39`),
  structured request logs enriched with a server-generated correlation id (`LoggingSetup.cs:43-62`,
  `Services/Security/CorrelationIdMiddleware.cs:29-43`), OpenTelemetry tracing/metrics with an optional OTLP exporter
  (`Startup/ObservabilitySetup.cs:16-36`) and split liveness/readiness endpoints (`Program.cs:125-138`,
  `Startup/ApplicationServices.cs:57-58`).
- **CI has real gates.** `dotnet-ci.yml` builds, runs web/mobile/JavaScript tests, enforces a coverage floor and fails
  on vulnerable NuGet packages (`.github/workflows/dotnet-ci.yml:23-42`), and a second job runs SQL Server and
  browser tests requiring zero failures and zero skips (`dotnet-ci.yml:132-153`). CodeQL runs
  `security-and-quality` queries (`.github/workflows/codeql.yml:42-52`) and Dependabot covers NuGet, npm and
  Actions weekly (`.github/dependabot.yml:1-39`).

## Findings

| ID | Severity | Finding | Evidence | Recommendation |
|---|---|---|---|---|
| PR1 | High | The production web deploy runs on every push to `main` in parallel with CI and CodeQL: there is no `needs:`, no `workflow_run` trigger and no protected `environment` approval, so a commit that fails tests or security scanning can be live before the checks finish. | `.github/workflows/web-release.yml:3-21` (push trigger, single job, no `needs`/`environment`); `.github/workflows/dotnet-ci.yml:3-7`; `.github/workflows/codeql.yml:5-11` | Gate the deploy on CI + CodeQL (branch protection required checks or `workflow_run`), and add a protected `environment: production` with required reviewers. |
| PR2 | High | `cancel-in-progress: true` lets a second push cancel a deploy while msdeploy holds the site offline (`AppOffline`). A killed run can leave `app_offline.htm` behind, taking production down until someone removes it. Deploys are also not atomic (file-by-file sync). | `.github/workflows/web-release.yml:26-28`, `:99` (`-enableRule:AppOffline`) | Use `cancel-in-progress: false` for deploys (as the Android workflow does, `android-release.yml:17-19`) and add a defensive post-deploy cleanup of `app_offline.htm`. |
| PR3 | Medium | No rollback automation: the post-deploy probe is the last step, so a failed probe leaves the broken release live, and the publish output is not uploaded as an artifact for a quick redeploy. Rollback is a documented manual re-run of an old workflow. | `.github/workflows/web-release.yml:116-136`; `docs/articles/runbook.md:28-33` | Upload `publish/` as an artifact and redeploy the previous artifact automatically when verification fails; test the rollback path. |
| PR4 | Medium | `DoNotDeleteRule` plus the skip list means files deleted from the project are never removed from the server, so stale DLLs/views/config can shadow the release indefinitely. | `.github/workflows/web-release.yml:100`, `:103-109` | Restrict non-deleting behavior to the skipped data folders (uploads, logs, App_Data) or periodically redeploy cleanly from a backup. |
| PR5 | Medium | The Web Deploy endpoint is called with `-allowUntrusted` (no TLS certificate validation), the deploy password appears in the msdeploy argument list (masked only by string replacement), and the FTP password is reused as the Web Deploy password when the dedicated one is absent. | `.github/workflows/web-release.yml:98`, `:101`, `:113`, `:87-91` | Remove `-allowUntrusted` (or pin the certificate), use a dedicated least-privilege deployment credential, and avoid reusing the FTP password. |
| PR6 | Medium | Database migrations are a manual responsibility; the deploy workflow neither applies nor checks them, so deploying code that requires an unapplied migration breaks production, and there is no pre-deploy database backup step in the pipeline. | `.github/workflows/web-release.yml` (no migration step); `docs/wiki/06-deployment-and-ci.md:9`; `README.md:59-64` | Add a reviewed migration gate (pending-migrations check or an explicit migration job) and require a DB backup before deploying. |
| PR7 | Medium | The connection string is only checked for null/whitespace, so the checked-in `CHANGE_ME` placeholder passes and the app starts with a broken database instead of failing fast (inconsistent with `ConfigSecrets`). | `Startup/ApplicationServices.cs:31-33`; `appsettings.json:3`; contrast `Services/Security/ConfigSecrets.cs:17-20` | Validate `ConnectionStrings:Default` with `ConfigSecrets.Require` (or parse it) so startup fails on placeholders. |
| PR8 | Medium | Backups are stored only under the application content root, on the same host/disk as the database, and retention is capped at 30 files. Host or disk loss destroys the database and its backups together. | `Services/Backup/ScheduledBackupService.cs:67-75,191-193,322-324` | Copy the encrypted backups off-host (FTP/blob) and alert when the newest backup is too old. |
| PR9 | Medium | The backup encryption key is derived from `Encryption:SecretKey` with no key versioning or rotation: the artifact records a hardcoded version constant, and the runbook states rotation is not supported. Losing or rotating the secret makes every existing backup unreadable. | `Services/Backup/BackupFileProtector.cs:31-34`; `ScheduledBackupService.cs:18`; `docs/articles/runbook.md:52-53` | Introduce a versioned key ring with a re-encryption tool, escrow the key, and run a documented restore drill. |
| PR10 | Low | HSTS runs with default options (30-day max-age, no subdomains, no preload). | `Program.cs:92-96` (`app.UseHsts()` with no `HstsOptions`) | Configure one year, `IncludeSubDomains` and `Preload` once the domain set is confirmed. |
| PR11 | Low | Forwarded headers: with no `Proxy:KnownProxies` configured, only `X-Forwarded-Proto` is honored, and ASP.NET Core then trusts it from any client, so a caller can spoof the request scheme. | `Startup/HostingSetup.cs:96-119`; no `Proxy` section in `appsettings.json` | Set `Proxy:KnownProxies` to the hosting proxy addresses in production. |
| PR12 | Low | `/health/live`, `/health/ready` and `/health` are anonymous and reveal database reachability; nothing in the repository consumes them (no uptime monitor, no IIS health-check/auto-heal configuration), and no alerting exists. | `Program.cs:125-138`; `web.config:8-12` | Keep the payload minimal, wire the endpoints into uptime monitoring and app-pool auto-start, and add alerts. |
| PR13 | Low | A database outage at startup does not fail fast: the localization refresh swallows the DB error and the app keeps serving in degraded mode. Readiness reports it, but IIS does not gate on readiness, so users see error pages until the DB returns. | `Program.cs:40-41`; `Services/Localization/LanguageAdministrationService.cs:111-131` | Decide this intentionally and document it; if fail-fast is preferred, rethrow on startup and rely on the host restart, otherwise add host-level readiness gating. |
| PR14 | Low | Production configuration is not in source control and is explicitly skipped during deployment, so the deployed settings cannot be reviewed and drift silently. | `.gitignore:11`; `.github/workflows/web-release.yml:108` | Keep a secret-free `appsettings.Production.json` in the repository, deploy it, and manage secrets only via environment variables. |
| PR15 | Low | Logs and telemetry stay on the same host: Serilog writes local files with 14-day retention, and the OTLP endpoint is empty by default, so tracing/metrics exporters are off unless the server sets one. Disk loss loses the evidence. | `Startup/LoggingSetup.cs:27-39`; `Startup/ObservabilitySetup.cs:16-36`; `appsettings.json:24-27` | Ship logs off-host, set `OpenTelemetry:Endpoint` in production and alert on 5xx/health failures. |
| PR16 | Low | Third-party and first-party actions are pinned to movable tags, not commit SHAs, so a compromised tag could run with deployment secrets. | `.github/workflows/android-release.yml:146` (`SamKirkland/FTP-Deploy-Action@v4.3.5`); `web-release.yml:55,58`; `dotnet-ci.yml:18,20` | Pin actions to full commit SHAs (Dependabot keeps them updated). |
| PR17 | Low | The Android APK is uploaded to production before it is verified; if the public download check fails, the unverified APK stays live with no removal step. The iOS workflow is artifact-only (manual App Store submission) and has no versioning or rollback. | `.github/workflows/android-release.yml:145-155` then `:166-217`; `.github/workflows/ios-release.yml:6-8,75-81` | Upload to a staging path, verify, then promote; document the iOS release and rollback process. |
| PR18 | Info | The deployment assumes a single instance: restore sessions, rate-limit counters, session/temp-data and the distributed cache are all in-memory, so an app-pool recycle loses pending restore previews and resets throttles. | `Services/Backup/BackupService.cs:28-34`; `Startup/HostingSetup.cs:43-92`; `Startup/ApplicationServices.cs:126` | Document the single-instance assumption; move to a distributed cache/DB-backed restore session before scaling out. |

## Remediation status (Dec 2026)

Findings below were remediated in code and CI; the original table is kept as the audit record.

| ID | Status | Resolution |
|---|---|---|
| PR1 | Resolved | `web-release.yml` triggers via `workflow_run` on a successful `.NET build and test` (plus `workflow_dispatch`) and uses `environment: production` for required reviewers. The deploy job additionally requires the CI run to be a same-repo `push` on `main` and checks out/deploys `workflow_run.head_sha`. |
| PR2 | Resolved | `cancel-in-progress: false`, `publish/` uploaded as a rollback artifact, and an `always()` step removes any stale `app_offline.htm`. |
| PR3 | Partially resolved | `publish/` is uploaded as an artifact for quick redeploy; automatic rollback-on-failed-probe is still an operational step. |
| PR4 | Resolved | `DoNotDeleteRule` removed; only data/upload/log directories and `appsettings.Production.json` are skipped. |
| PR5 | Resolved | `-allowUntrusted` removed, dedicated `MONSTER_WEB_DEPLOY_PASSWORD` required (no FTP password fallback), deploy password masked in msdeploy output. |
| PR6 | Resolved (human-approval gate) | Release requires a `MONSTER_DB_BACKUP_REFERENCE` production environment variable and reports migration file count in the job summary, but the workflow only verifies the reference is non-empty; operators must confirm the backup exists and required migrations are applied before approving the `production` environment. CI runs `scripts/tools/check-migrations.ps1`. |
| PR7 | Resolved | `Startup/ApplicationServices.cs` validates `ConnectionStrings:Default` with `ConfigSecrets.Require`. |
| PR8 | Resolved (opt-in target) | `Services/Backup/OffHostBackupPublisher.cs` copies each encrypted scheduled backup to `Backups:OffHostDirectory` (UNC/absolute path) and verifies its SHA-256; configure it in production. Off-host replication failure is logged/audited as critical but does not discard the local encrypted backup. |
| PR9 | Resolved | `BackupFileProtector` now supports a versioned key ring (`Encryption:BackupKeyVersion`, `Encryption:RetiredBackupKeys`) with v1 backwards compatibility; `BackupArtifacts.EncryptionKeyVersion` records the active version. |
| PR10 | Resolved (preload opt-in) | `Program.cs` configures HSTS for 365 days with `IncludeSubDomains`; `Security:Hsts:Preload` defaults to `false` and should only be enabled after confirming every subdomain serves HTTPS. |
| PR11 | Resolved | `Startup/HostingSetup.cs` fails closed (`ForwardedHeaders.None`) unless `Proxy:KnownProxies` is configured, and rejects invalid proxy IPs at startup. This is safe for Monster/IIS in-process hosting (`web.config` `hostingModel="inprocess"`), where ANCM supplies the real HTTPS scheme; set `Proxy:KnownProxies` only behind a trusted external reverse proxy. |
| PR18 | Documented | Single-instance assumption is declared in `appsettings.json` (`Hosting:SingleInstance`) and `docs/articles/runbook.md`. |

Remaining lower-severity operational items (PR12–PR17) require host/monitoring configuration outside this repository; see `docs/articles/runbook.md`.

## Verified positives

- Restores never overwrite append-only evidence (audit events, poll ballots and lifecycle events, retention events)
  even when `overwrite` is requested (`Services/Backup/BackupService.Restore.cs:471-477`).
- The Android release refuses to upload unless `apksigner` confirms the pinned production signer fingerprint and no
  debug certificate (`android-release.yml:112-126`), and the temporary keystore is deleted in an `always()` step
  (`android-release.yml:158-164`).
- Data-protection keys are stored outside the content root in production and encrypted with AES-GCM derived from the
  application secret (`Startup/DataProtectionSetup.cs:22-39`); the runbook documents that this key must never be
  rotated in place (`docs/articles/runbook.md:52-57`).
- Security headers (nonce-based CSP, nosniff, frame-options, referrer policy) and secure cookies are applied in
  production (`Startup/SecurityHeadersMiddleware.cs:35-59`, `Program.cs:23-25`, `Startup/AuthenticationSetup.cs:25,131,138,145`).
- `web.config` hides `logs`, `Backups` and `keys` from browser access and runs in-process with stdout logging off
  (`web.config:8-23`).
