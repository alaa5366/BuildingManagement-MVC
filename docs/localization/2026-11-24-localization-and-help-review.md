# Localization and Help Review — 2026-11-24

## Completed

- Corrected neutral `Shared.resx` culture mapping to English (`en`) in `LanguageAdministrationService`; added unit tests for neutral and culture-specific resource names.
- Repaired 31 malformed Arabic resource values.
- Added and translated ten customer-facing Help sections covering platform capabilities, tenant workspace and roles, buildings and residents, finance, maintenance and communication, QR/presence/DVR, platform administration, subscriptions and payments, security, backup and languages.
- Localized the primary customer and administration screens for Tenant Billing, SaaS tenant portfolio/details, plan catalog and version creation, tenant provisioning, manual payment review, MFA sign-in, recovery codes, account workspace selection, personal settings, global integration settings, Audit Trail, Application Logs and System Health.
- Removed Arabic-only/English fallback logic from Application Logs; all metric labels, filters, component types, time presets and export actions now use four-language resources.
- Added resource keys for payment methods and proof handling, subscription states/actions, role explanations, operational metrics, audit filters, account identity/security settings and platform administration.
- Added `scripts/Complete-LocalizationAndHelp.ps1` to reproduce the resource/help updates and seed the three approved LocalDB QA databases. Database seeding is insert-only for missing keys/values and preserves existing administrator-entered translations.

## Resource and database coverage

- Razor views contain 1,290 distinct literal `Loc.T("...")` keys; every key exists in neutral `Resources/Shared.resx`.
- Each approved QA database contains 2,167 translation entries.
- Each language (`ar`, `en`, `fr`, `de`) has 1,645 non-resource/dynamic translation values and zero missing values for the corresponding dynamic translation entries.
- All four cultures are enabled in each of the three QA databases.
- No schema changes or migrations were required in this pass.

| QA database | Entries | Per-culture dynamic values | Missing values |
|---|---:|---:|---:|
| BuildingManagement_RestoreTest | 2,167 | 1,645 | 0 |
| BuildingManagement_DeepQA_20261120 | 2,167 | 1,645 | 0 |
| BM_QA_MFA_20261121 | 2,167 | 1,645 | 0 |

## Remaining UI review

Literal resource-key coverage is not equivalent to a complete visual localization audit. Some older screens still contain hardcoded text, dynamic messages, status values, or labels that require contextual review. Continue the same four-language pass through the remaining building/resident workflows, wallet/finance, maintenance, QR, reports, backup/restore, notifications and operational settings screens. Preserve technical identifiers, provider names, currency codes and protocol values where translation would be misleading. Verify right-to-left layout, date/number formatting, validation summaries and JavaScript-generated messages in all four cultures.

## Verification

- `dotnet build BuildingManagementMVC.csproj --configuration Release --no-restore`: passed, 0 warnings and 0 errors.
- `dotnet test BuildingManagementMvc.slnx --configuration Release --no-restore`: passed, 809/809 tests, 0 failed, 0 skipped.
- SQL Server integration project: 6/6 passed on each of the three approved QA databases (18/18 total), including concurrent tenant membership seat-limit enforcement and duplicate pending-payment protection.


## Culture-specific resource validation

A second pass compared every literal Razor `Loc.T` key against each of `Shared.en.resx`, `Shared.ar.resx`, `Shared.fr.resx` and `Shared.de.resx`: all 1,290 keys exist in all four files. None of those values is empty or contains Unicode replacement characters / repeated question-mark replacement text. Application Logs no longer has Arabic-only language branches. Remaining identical labels in French/German are primarily standard technical terms, acronyms, product names, currency codes and common cognates; visual review is still required for context and RTL presentation.
