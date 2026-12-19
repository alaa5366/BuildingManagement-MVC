# Localization Cleanup — Review Findings

**Review date:** 2026-11-24  
**Scope:** QA databases only; no database rows were changed.

## Report snapshot

The report generated at 2026-11-24 16:53:17 (+02:00) contains:

| QA database | Translation entries | Translation values | Candidate rows |
|---|---:|---:|---:|
| BuildingManagement_RestoreTest | 2,294 | 8,687 | 174 |
| BuildingManagement_DeepQA_20261120 | 2,167 | 8,037 | 171 |
| BM_QA_MFA_20261121 | 2,167 | 8,037 | 171 |

There are 516 database/key candidate rows representing 174 distinct keys. The three keys present only in `BuildingManagement_RestoreTest` are:

- `LanguageAdmin_FallbackInvalid`
- `LanguageAdmin_ResourceScanNote`
- `LanguageAdmin_SearchPlaceholder`

The original CSV reports zero static source references for every candidate. That means the keys were not found as literal tokens in the scanned application files; it does **not** establish that they are safe to delete.

## Resource-file verification

Every one of the 174 distinct candidate keys was found in the resource file named by its `SourceGroup`:

| Resource file | Candidate keys verified |
|---|---:|
| `Resources/Shared.resx` | 26 |
| `Resources/Shared.en.resx` | 1 |
| `Resources/Shared.fr.resx` | 147 |
| **Total** | **174** |

These are real resource definitions, not missing resource entries. Deleting only their database rows would not remove the compiled resource fallback.

## Runtime and re-creation risks

The repository contains runtime lookup paths that make a zero-result literal search insufficient:

- `Services/LocStringLocalizer.cs` implements `IStringLocalizer` and forwards arbitrary key names to `Loc.T(name)`.
- `Views/ResidentHome/Index.cshtml` selects a greeting key at runtime and passes it to `Loc.T(greetingKey)`.
- `Views/SaasPlatform/Index.cshtml` and `Views/SaasPlatform/Details.cshtml` compose status translation keys from runtime values.
- `Services/LanguageAdministrationService.cs` scans `Resources/Shared*.resx`, creates missing `TranslationEntries`, reactivates existing entries, and creates or repairs culture values from the resource files. Therefore, deleting a resource-backed database entry alone is not durable.

## Decision

**Do not run the deletion mode against this report.** No key is approved for automatic deletion from this evidence.

The cleanup script has been hardened to:
1. Parse `Resources/Shared*.resx` and record which candidate keys still have resource definitions.
2. Detect variable/composed `Loc.T` and `Loc.Js` keys, `Loc.JsonDict` call sites, and `IStringLocalizer` adapters.
3. Block `-Apply` when dynamic/external lookup paths exist or any candidate remains defined in a source resource file.
4. Continue to target only the three approved QA databases.

## Validation status

- Repository report and candidate CSV inspected.
- Candidate keys cross-checked against the matching resource files.
- Runtime lookup and resource re-scan behavior inspected in source.
- No database deletion or mutation performed.
- The revised PowerShell script has been reviewed statically, but has **not** been executed on the local Windows machine because Desktop Commander is currently offline. Run it in report-only mode after pulling the commit and inspect the new JSON/CSV before considering any further action.
