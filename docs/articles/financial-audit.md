# Financial audit

Scope: the money paths of the web application and the mobile API - deposits, the ledger, apartment balances
and invoices. This is a static review backed by the test suite, not a forensic reconciliation of production data.

## What is verified

- **One immutable ledger is the source of truth.** Balances are summed from posted entries only
  (`LedgerPostingService.GetApartmentBalanceAsync`), never from mutable apartment columns.
- **Idempotent posting.** Every posting carries an idempotency key; a replay with the same payload returns the
  original transaction id and a replay with a different payload is rejected
  (`LedgerPostingService.PostAsync`). A unique index (`UX_LedgerTransactions_Idempotency`) backs it in SQL Server.
- **Serializable posting.** Each posting runs in a serializable transaction, checks that the period belongs to
  the building and is open, that every apartment belongs to the building and that every entry falls inside the
  period.
- **One currency per transaction** and normalized ISO currency codes.
- **Deposit lifecycle.** Confirmation and reversal post distinct idempotency keys
  (`payment-deposit:{id}:confirm`, `payment-deposit:{id}:reverse`) in `TargetDepositWorkflowService`.
- **Evidence in tests:** `LedgerPostingServiceTests`, `TargetDepositWorkflowServiceTests`,
  `FinancialIsolationTests`, `FinanceCommandValidationTests` and the invoice tests all run in CI.

## Findings

| ID | Severity | Finding | Evidence | Recommendation |
|---|---|---|---|---|
| F1 | Medium | `PostAsync` is documented as posting a *balanced* transaction, but it never checks that the signed amounts of a transaction sum to zero. A caller bug could post an unbalanced set silently. | `Data/LedgerPostingService.cs` (summary at line 23 vs. validation at 38-65, no sum check) | Either enforce `lines.Sum(x => x.SignedAmount) == 0` (when the ledger is double-entry per transaction) or change the contract wording and document why apartment wallets are single-sided. |
| F2 | Low | Two concurrent requests with the same idempotency key both miss the `existing` row; the loser fails with a raw unique-index `DbUpdateException` instead of the graceful idempotent replay. | `Data/LedgerPostingService.cs:75-139` + `Data/FinanceModelConfiguration.cs:126` (`UX_LedgerTransactions_Idempotency`) | Catch the unique violation and re-read the existing transaction, or accept the failure and document it (the caller must retry). |
| F3 | Medium | Two calculation engines still coexist: the ledger (target) and the legacy monthly aggregates (`WalletService`, rounded to 2 decimals). Some mobile and lifecycle flows still read the legacy aggregates, so their numbers can differ from the ledger by rounding. | `Services/Finance/WalletService.Calculations.cs:107,149,160`; `Services/Finance/TargetWalletReadService.cs:11`; `Services/Mobile/Core/MobileApiRegistration.BuildingManagement1.cs:78-80` | Finish the migration tracked as entry #9 in `legacy-paths.md`; until then, keep every balance the UI shows on one engine per screen. |
| F4 | Info | Reversals are compensating posted entries rather than status flips, so the balance query stays correct without special cases. | `Data/TargetDepositWorkflowService.cs:445`; `GetApartmentBalanceAsync` filters posted transactions only | None. |

## Remediation status (Dec 2026)

| ID | Status | Resolution |
|---|---|---|
| F1 | Resolved | Clarified the `LedgerPostingService.PostAsync` contract: each line is an independent apartment-wallet movement, so per-transaction signed amounts are intentionally not required to sum to zero. `SoftDeletedApartmentFinancialGuardTests` documents the single-sided model. |
| F2 | Resolved | Unique-key violations during concurrent idempotent posts re-read the winner and return it when the payload matches; mismatched payloads are rejected. |
| F3 | Open (tracked) | Legacy monthly aggregates (`WalletService`, 2-decimal rounding) still coexist with the 4-decimal ledger; entry #9 in `docs/articles/legacy-paths.md` tracks the full cutover. New financial paths use `LedgerPostingService` and the `Target*` services only. |
| F4 | Info | No change needed: reversals remain compensating posted entries. |

## Verified positives

- A closed financial period rejects postings (`LedgerPostingService.cs:141-142`).
- Ledger lines must reference apartments of the same building (`LedgerPostingService.cs:144-149`).
- Effective timestamps must be UTC and inside the period (`LedgerPostingService.cs:53-56,151-157`).
- The invoice PDF and QR flows read the same ledger-backed wallet service (covered by the invoice tests).
