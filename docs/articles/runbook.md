# Operations runbook

Practical steps for operating and recovering the Building Management deployment. Update it whenever a
workflow, secret or endpoint changes.

## Health checks

| Endpoint | Meaning |
|---|---|
| `/health/live` | The process is up (no database check) |
| `/health/ready` (and `/health`) | The database is reachable |

Tracing and metrics use OpenTelemetry (ASP.NET Core + HttpClient). They are exported over OTLP only when
`OpenTelemetry:Endpoint` is set (for example `http://collector:4317`); without it the instrumentation stays local.
Serilog keeps writing to `logs/serilog` (and to any configured sink).

## Deployment model and single-instance assumption

The production web application is deployed as a **single instance** (one IIS app pool/worker).
Restore preview sessions, rate-limit counters, session/temp data, `KeyedLock` and in-memory localization
caches are process-local; scaling out to multiple workers requires moving those to a distributed store
first. This assumption is recorded as `Hosting:SingleInstance` in `appsettings.json`.

## Deploy the web application

1. Take a verified database backup and record its reference in the `production` environment variable
   `MONSTER_DB_BACKUP_REFERENCE`. The workflow requires this value, but it is a human-approval gate
   (it does not prove the backup exists). Confirm all required migrations are applied before approving
   the environment gate.
2. Merge to `main`. The `Web Production Release` workflow runs only after `.NET build and test`
   succeeds for the same repository's `push` to `main` (`workflow_run`) and checks out that exact
   `head_sha`. It requires `MONSTER_FTP_SERVER`, `MONSTER_FTP_USERNAME` and the dedicated
   `MONSTER_WEB_DEPLOY_PASSWORD`; production approval gates the actual deploy.
2. Watch the run: `gh run list --workflow web-release.yml --limit 3`.
3. After it succeeds, open the site and check:
   - sign-in page loads,
   - `/health/ready` returns healthy,
   - one resident and one admin sign-in,
   - a wallet page and a report page.
4. If something is wrong, see Rollback.

## Rollback the web application

1. Re-run the previous successful `Web Production Release` run (GitHub Actions: open the previous run and
   re-run it), or redeploy its artifact.
2. Database migrations are forward-only: if the failed release applied a migration, code rollback alone may
   not be enough. Restore the pre-release backup instead (see below) and involve the owner.

## Restore a backup

1. Take a copy of the current database first.
2. Use the application's Backup screen (SuperAdmin) or the restore integration tests as a reference.
3. Restores only accept an archive that was previewed in the same session (digest-checked, single use).
4. After a restore, sign in and check buildings, residents and the wallet.
5. Legacy plain-text PINs are not re-hashed automatically; reconcile credentials through the controlled
   enrollment process.

## Close a financial period

- Building admins close a period from the Wallet page (financial period close form). The action is
  POST-only with antiforgery, requires `wallet.manage`, and refuses to close when pending deposits or
  unfinished ledger transactions remain in the period.
- Closing stamps the actor/time and writes a `FinancialPeriodClosed` audit event. Closed periods are
  not reopened by the application.

## Suspend / reactivate a tenant

- Suspend or reactivate from the SaaS platform tenant page (SuperAdmin). A reason of 10-500 characters is
  required and the action is audited.
- Suspension blocks tenant access but deletes no data.

## Secrets and keys

- **Never rotate `Encryption:SecretKey` in place without escrowing the old value.** It protects stored
  DVR passwords, backup archives and the data-protection key ring. Only backup archives use the
  versioned key ring below; DVR credentials and the data-protection key ring still require the
  original secret (or a controlled re-encryption/migration) to remain readable. Backup archives now
  carry a key version:
  - Set `Encryption:BackupKeyVersion` to a new identifier (for example `backup-key-2027-01`) and keep
    the previous secret under `Encryption:RetiredBackupKeys:<old-version>` so existing archives remain
    readable. For archives written before versioning, use key `backup-file-protector-v1`.
  - Every new `BackupArtifacts` row records `BackupFileProtector.ActiveKeyVersion`; escrow retired
    secrets in the secret store and run a restore drill after rotation.
- Configure `Backups:OffHostDirectory` to an absolute path or UNC share outside the web server so
  encrypted scheduled backups are replicated off-host and verified by SHA-256. Replication failure is
  logged and audited (`backup.offhost_replication_failed`) but the local encrypted backup is still kept;
  monitor the newest off-host backup age and alert if it is older than the backup frequency.
- `Qr:SecretKey` / `Excel:SecretKey` rotation invalidates existing QR/set-PIN tokens; they expire quickly.
- `Jwt:SigningKey` rotation ends mobile sessions (they must sign in again).
- Data-protection keys live in `DataProtection:KeysPath`; back them up with the database.
- HSTS preload is opt-in (`Security:Hsts:Preload`, default `false`); enable it only after confirming
  every subdomain serves HTTPS, because preload is difficult to undo.
- After any secret change, redeploy with the new value and verify sign-in.

## Certificate and domain

- Before expiry: renew the TLS certificate at the host/proxy, then verify HTTPS.
- New domain: add it to `AllowedHosts` before pointing DNS, otherwise requests fail with 400.

## Incident playbook

| Symptom | First checks | Mitigation |
|---|---|---|
| Site down | `/health/live`, hosting status, recent deploy | Rollback or restart from host panel |
| 500 spike | Serilog file under `logs/serilog`, recent deploy | Rollback; inspect correlation IDs |
| Database unavailable | `/health/ready`, SQL Server service, disk space | Restart SQL Server, free disk, restore if corrupt |
| Slow pages | SQL Server CPU, missing-index report, table locks | Run index maintenance in a window |
| Suspected breach | Audit log, sign-in logs, active sessions | Rotate affected secrets, force re-auth, notify owner |
| Disk full | Logs and backup folders | Trim old logs/backups per retention |

## Scheduled work

- Weekly: update statistics (`scripts/database/sql/Maintenance-IndexesAndStatistics.sql`).
- Monthly: review index fragmentation and missing-index suggestions.
- Quarterly: restore drill into a separate database and run the SQL Server integration tests against it.
- Quarterly: review Dependabot pull requests and the license inventory.
