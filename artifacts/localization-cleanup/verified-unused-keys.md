# Verified unused localization keys

Reviewed against the current application source on 2026-11-24.

- 147 keys were defined only in `Resources/Shared.fr.resx`.
- The cleanup candidate scan reported zero source references for each key.
- Repository-wide code searches grouped across all 147 keys returned only the French resource file and the historical cleanup candidate report; no controller, service, model, view, JavaScript, or test source references were found.
- None of the 147 keys matches the application's known dynamic lookup prefixes: `Greeting_`, `Backup_Collection_`, `PlanFeature_`, `PlanFeatureDescription_`, `Platform_Tenant_Status_`, `Platform_Subscription_Status_`, `Platform_Membership_Status_`, or `Tenant_Role_`.
- The keys are removed from the French resource file and listed in `Resources/VerifiedUnusedLocalizationKeys.txt`. The source scanner archives matching database translation entries only if they remain absent from source and every resource file.
- Existing custom translations are not overwritten. The six retained shared labels and the missing Application Logs labels are completed in the appropriate resource cultures.

The manifest is intentionally explicit and narrow; it does not authorize archiving arbitrary database-only translation keys.
