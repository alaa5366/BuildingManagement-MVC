# SaaS subscription billing cycles

The plan catalog supports four paid terms:

- Monthly: 1 calendar month
- Quarterly: 3 calendar months
- Semiannual: 6 calendar months
- Annual: 1 calendar year

Each plan stores an explicit price for each term. A zero price means that term is not offered for the plan. The server calculates payment amounts from the selected plan; submitted forms never supply an amount or currency. Payment approval snapshots the approved amount and currency on the subscription and extends the license by the matching calendar term.

Existing enum values remain stable: Trial=0, Monthly=1, Annual=2. Quarterly=3 and SemiAnnual=4 are appended. Existing plan rows receive zero-valued quarterly and semiannual prices, so no existing tenant is silently repriced or offered a new term.

## Database rollout

This change adds `QuarterlyPrice` and `SemiAnnualPrice` to `SubscriptionPlans` and expands the manual-payment billing-cycle constraint.

Apply the migration only after taking the normal QA database backup and confirming the connection string points to the designated QA/test database:

```powershell
dotnet ef database update 20261125002010_SaasQuarterlySemiAnnualBilling --connection "<QA SQL Server connection string>"
```

Do not run this command against production as part of code validation. Production rollout requires the normal approved deployment and backup window.
