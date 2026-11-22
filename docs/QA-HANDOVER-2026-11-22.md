# BuildingManagement-MVC — QA Handover
**Checkpoint date:** 2026-11-22  
**Repository:** `alaa5366/BuildingManagement-MVC`  
**Branch at checkpoint:** `main`  
**Baseline before this checkpoint:** `51844a3` (`fix: preserve receipt attachment when OCR parsing fails`)

## Purpose
This document is the restart point for the next work session. It records the verified state, code changes, test results, database boundaries, and the next actions. Do not assume any item marked pending has been completed.

## Verified code changes in this checkpoint

### Excel building import and account provisioning
- Excel template version advanced from `tpl_v3` to `tpl_v4`.
- Template no longer ships with a default administrator PIN or phone number.
- Phone and PIN cells are formatted as text so leading zeroes and PIN length survive Excel round trips.
- Resident PIN validation accepts 4–12 digits and rejects invalid/incomplete resident identity rows instead of silently padding or truncating credentials.
- Import groups resident apartments by normalized phone + PIN. Repeated phone numbers with different PINs create separate accounts.
- A resident identity matching the building administrator phone + PIN receives both apartment-scoped Resident assignments and the building-scoped BuildingAdmin assignment. If it does not match, a separate building-admin account is provisioned.
- Resident/account/credential/occupancy/role/audit creation is performed through a serializable transaction in `ResidentsService.CreateImportedAccountsAsync`.
- Import rollback attempts to remove the newly created building if later import steps fail.
- Added tests for the six-floor / 24-apartment pattern, same phone with six distinct PINs, four apartment scopes per floor account, one dual-role administrator, authentication for each PIN, and rejection of PINs longer than 12 digits.

### DVR credential handling
- `DvrService.RotateCredentialAsync` now creates a protected secret and credential-reference record when a media device has no prior reference, and reactivates an existing reference/secret when rotating credentials.
- This is code-level work only; it does **not** prove that a physical Hikvision DVR is reachable or that video is streaming.

### Backup/import controller
- Import now treats failure to reload a newly created building as an exception and attempts cleanup of the partially created building.
- Imported resident account provisioning is now delegated to the new transactional service method.

## Build and automated test evidence
Commands executed from the repository root:

```powershell
dotnet test .\Tests\BuildingManagement.Tests\BuildingManagement.Tests.csproj --no-restore -p:OutputPath=bin\SuperAdminHandoverQA\ -p:UseAppHost=false --verbosity minimal
```

Result: **738 passed, 0 failed, 0 skipped** (25 seconds).

```powershell
dotnet build .\BuildingManagementMVC.csproj --no-restore -p:OutputPath=bin\SuperAdminHandoverBuild\ -p:UseAppHost=false --verbosity minimal
```

Result: **Build succeeded, 0 warnings, 0 errors**.

## Manual Chrome activity verified
- Chrome was open on the local application at `http://localhost:8085` and displayed the Super Admin session.
- In the Financial Categories screen, a temporary QA expense category was created, renamed, then deleted. The final page showed the success message confirming deletion. The temporary test category was therefore not left in the category list.
- The visible Super Admin session remained authenticated after reconnect. A fresh OTP challenge did not appear during this resumed session, so fresh-login + OTP entry through the 2FA Authenticator remains unverified.
- A backup creation and restore-preview flow had been exercised in the current session: ZIP backup creation/download and preview were reported successful; the preview showed 67 data groups and approximately 4,434 records. Do not treat this as a completed restore or as proof that every backup option has been tested.
- The Excel workbook was prepared for the six-floor test pattern, but a complete browser import followed by database verification of the resulting building has **not yet been confirmed**.

## Camera / media data state
The Al-Noor media inventory was synchronized from the main `BuildingManagement` database into these QA databases:
- `BuildingManagement_RestoreTest`
- `BuildingManagement_DeepQA_20261120`
- `BM_QA_MFA_20261121`

Verified inventory in each target: **1 Hikvision DVR/media device and 3 active channels** (channels 1–3), using the same device/channel identifiers across the three databases. The required Al-Noor building row was copied into `BM_QA_MFA_20261121` only to satisfy the media foreign key. Legacy tables were retained; unrelated user/resident data was not copied. Pre-change backups were created and `RESTORE VERIFYONLY WITH CHECKSUM` passed for all three targets. `DBCC CHECKDB WITH NO_INFOMSGS` reported no errors in all three targets.

**Important limitation:** the legacy address was `127.0.0.1:554`, which failed a TCP connectivity check. No physical Hikvision address was known, no genuine camera endpoint was validated, and actual live video rendering in Chrome is still pending. Do not describe the cameras as live/streaming until a real reachable endpoint and browser playback are demonstrated.

## Database safety boundaries
- The primary `BuildingManagement` database was used as a read-only source for the camera inventory; it was not modified by the camera synchronization.
- QA data work must continue only against explicitly selected test databases.
- The Excel six-floor import has not been applied as a real production or test database import yet.
- Never copy legacy encrypted DVR credentials blindly between databases; use the application credential protection flow.
- No production schema migration was performed in this checkpoint.

## Pending work — resume from here

### Priority 1: complete real Super Admin verification
1. Confirm the target app instance and its connection string/database before every write test. Prefer the designated QA database; do not use production.
2. Start a genuinely fresh Super Admin login session, trigger the OTP challenge, bring the 2FA Authenticator window to the foreground, and enter the current OTP manually through the login UI. Do not read or record OTP values in logs or this report.
3. Continue a CRUD matrix for each Super Admin module: list/view, create, edit, deactivate/delete, validation, authorization, audit trail, and rollback/cleanup of test records.
4. Test backup creation, preview, download, and a controlled restore into the dedicated restore-test database. Verify record counts and integrity after restore.

### Priority 2: complete Excel round-trip and real building creation
1. Download a fresh signed `tpl_v4` template through Chrome.
2. Populate a six-floor building with four apartments per floor (24 total), phone `01119221000` repeated on all floors, and floor PINs `111111`, `222222`, `333333`, `444444`, `555555`, `666666`.
3. Set exactly one account as building administrator. The intended account should also retain Resident access for its apartment scope.
4. Upload the edited workbook in Chrome, inspect validation/preview, confirm import only in the selected QA database, then verify: one building, six floors, 24 apartments, six phone+PIN identities, one building-admin role, and four resident apartment scopes per floor identity.
5. Authenticate each of the six floor identities using the browser UI and verify scope isolation. Ensure the same phone with a different PIN resolves to the correct account.
6. Record the generated building number and test-only account references in the session's secure test notes, not in this public handover file.

### Priority 3: camera live-view
1. Discover the actual Hikvision DVR IP/hostname from the router/DHCP leases, local network inventory, or the building administrator; do not guess a live device address.
2. Use a clearly marked test endpoint only if the user explicitly wants a simulator. Do not mistake a placeholder IP or loopback address for a real DVR.
3. Configure an authorized RTSP/HLS/WebRTC path using the application-supported secure credential mechanism.
4. Open the Al-Noor camera page in Chrome and prove actual playback for all intended channels; capture the browser result and relevant server logs without exposing credentials.

### Priority 4: payment receipt image links
- Investigate historical receipt/image references in the main `BuildingManagement` database and determine whether their underlying files still exist.
- Map each source reference to the correct payment/deposit record and storage object.
- Back up each target first; then synchronize only the required image objects/references into the three QA databases and verify image preview from the UI.
- Do not copy arbitrary files or alter financial status/ledger data as part of image-link repair.

## Working tree and Git
At the time of report creation, the local working tree contains changes in:
- `Controllers/BackupController.cs`
- `Services/DvrService.cs`
- `Services/ExcelImportService.cs`
- `Services/ExcelTemplateService.cs`
- `Services/ResidentsService.cs`
- `Tests/BuildingManagement.Tests/ResidentsServiceTestContext.cs`
- `Tests/BuildingManagement.Tests/ResidentsServiceTests.cs`
- New `Tests/BuildingManagement.Tests/ExcelImportServiceTests.cs`

This report is also intended to be committed. The build and test results above were obtained against this working tree. If any further edits are made before the commit, rerun the relevant tests.

## Resume instruction
Start by checking `git status`, current branch and remote, then read this file. Confirm the QA database connection string for the Chrome app instance before performing any write. Continue with Priority 1 (fresh Super Admin OTP login and CRUD matrix), then Priority 2 (real six-floor Excel import). Do not repeat already verified camera database synchronization unless a validation finds drift.
