# Localization and Help Review — 2026-11-24

## Completed in this pass

- Verified the earlier navigation-permission and garbled-text fixes from `c5d0b2b` are ancestors of `main`; no duplicate implementation was needed.
- Corrected `LanguageAdministrationService` resource culture mapping: neutral `Shared.resx` is English (`en`), not Arabic (`ar`). Added unit coverage for neutral and culture-specific resource names.
- Repaired 31 Arabic resource values that contained question-mark replacement text.
- Added 10 customer-facing Help sections covering system capabilities, tenant workspaces and roles, buildings and residents, finance and reports, maintenance and communication, QR/presence/DVR, platform administration, subscriptions and payments, and security/backup/languages.
- Added English, Arabic, French and German copy for the new Help sections.
- Added translations for the six source-referenced keys that were missing in one or more cultures.
- Added `scripts/Complete-LocalizationAndHelp.ps1` to reapply the Help/resource updates and seed the three explicitly approved LocalDB QA databases. The script inserts missing rows only and does not overwrite existing administrator-edited translations.

## QA database results

The three QA databases were populated successfully. Each now contains 1,879 translation entries and 6,882 translation values:

| Culture | Values per database |
|---|---:|
| Arabic (`ar`) | 1,725 |
| English (`en`) | 1,725 |
| French (`fr`) | 1,876 |
| German (`de`) | 1,556 |

A source-key coverage query found zero missing values for literal localization keys discovered in Controllers, Services, Views and JavaScript across all four cultures. All four languages were enabled in each database. The dynamic localization migration and Arabic metadata correction were already applied; this pass made no schema changes and ran no migrations.

## Screen-level review still in progress

The literal-key coverage check does not prove every visible label is localized. A separate heuristic scan of the 99 Razor views identified additional static text candidates, especially in Account/MFA, Tenant Billing, SaaS administration, Settings, Application Logs, Audit Trail, System Health and Identity Governance. Some candidates are technical identifiers, provider names, abbreviations or Razor fragments and must not be blindly translated. These remaining candidates need controlled conversion to `Loc.T(...)` and reviewed translations in a follow-up pass; this review does not claim that every static label has already been localized.

## Verification

- `dotnet build BuildingManagementMVC.csproj --configuration Release --no-restore`: passed, 0 warnings and 0 errors.
- `dotnet test BuildingManagementMvc.slnx --configuration Release --no-restore`: passed, 809/809 tests, 0 failed, 0 skipped.
