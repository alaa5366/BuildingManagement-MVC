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

## Pre-production localization follow-up — 2026-11-24

- Replaced the remaining visible hardcoded sidebar labels with resource keys and verified that all 39 sidebar keys are present in the neutral, Arabic, English, French and German resources.
- Corrected the neutral English values for the new sidebar labels and made resource scanning process culture-specific files before the neutral resource, preventing neutral values from shadowing explicit translations on first import.
- Changed runtime resolution to prefer the requested culture's database/resource value before configured fallback and neutral/default values. Invalid key echoes, replacement characters, repeated question marks and common UTF-8 mojibake sequences are rejected; Arabic punctuation following ط/ظ is no longer treated as corruption.
- Updated Language Management coverage to count usable database or culture-specific resource translations, distinguish invalid values from missing values, and calculate the actual number of languages completed per key.
- Localized the Language Management screen and its validation/import/scan feedback in Arabic, English, French and German.
- Connected the topbar language selector to the enabled language catalog so newly enabled cultures are selectable; the selector chooses one best culture match and the language endpoint falls back to an enabled default.
- Expanded CSV export to include resource-backed and empty translation rows. CSV import now supports quoted commas/newlines, restores the spreadsheet-safety prefix, avoids the 5,000-row truncation, and batches key lookups below SQL Server's 2,100-parameter limit.
- Added tests for culture fallback precedence, Arabic mojibake detection, resource-backed coverage, invalid key values, resource export, and quoted/multiline CSV import. The mobile sidebar also clears desktop-collapse styling when the viewport changes and keeps its expanded state accessible.

### Verification status for this follow-up

The source/resource consistency checks found no duplicate resource keys, no missing keys used by the sidebar/topbar/Language Management views across the supported cultures, and no remaining hardcoded Arabic text in those reviewed views. **The new code and tests have not yet been built or executed in this follow-up session.** Do not promote this follow-up to production until Release build, the full test suite, and a visual four-culture smoke test pass on the target QA environment.
