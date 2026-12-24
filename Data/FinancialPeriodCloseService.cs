using System.Data;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Data;

/// <summary>
/// Production path for closing a building-local financial period (finding DB11).
/// Writes the close stamp/actor and an audit event in one serializable transaction, and refuses
/// to close while pending deposits or unfinished ledger transactions remain in the period.
/// </summary>
public sealed class FinancialPeriodCloseService(
    IDbContextFactory<AppDbContext> factory,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Closes an open building-local period, stamping the actor and writing an audit event in one
    /// serializable transaction after verifying that no pending deposits or unfinished postings remain.
    /// </summary>
    public async Task CloseAsync(
        string buildingId,
        Guid periodId,
        Guid actorAccountId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || buildingId.Length > 64)
            throw new ArgumentException("A valid building is required.", nameof(buildingId));
        if (periodId == Guid.Empty)
            throw new ArgumentException("A valid financial period is required.", nameof(periodId));
        if (actorAccountId == Guid.Empty)
            throw new ArgumentException("An authenticated actor is required.", nameof(actorAccountId));
        if (reason?.Length > 500)
            throw new ArgumentException("Close reason cannot exceed 500 characters.", nameof(reason));

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var period = await db.FinancialPeriods.SingleOrDefaultAsync(
            x => x.PeriodId == periodId && x.BuildingId == buildingId, cancellationToken);
        if (period is null)
            throw new InvalidOperationException("The financial period does not belong to this building.");
        if (period.Status == FinancialPeriodStatus.Closed)
            throw new InvalidOperationException("The financial period is already closed.");

        var actorIsActive = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where account.AccountId == actorAccountId && account.AccountStatus == 1 && !person.IsArchived
            select account.AccountId).AnyAsync(cancellationToken);
        if (!actorIsActive)
            throw new InvalidOperationException("An active target account is required to close a period.");

        // Both building-scoped admin role keys are used across the target schema; verify a live
        // non-revoked assignment scoped to this building before allowing a period close.
        var hasAdminRole = await db.UserRoleAssignments.AsNoTracking().AnyAsync(
            x => x.AccountId == actorAccountId &&
                 (x.RoleKey == "building-admin" || x.RoleKey == "admin") &&
                 x.RevokedAtUtc == null && x.ScopeType == 1 && x.ScopeBuildingId == buildingId,
            cancellationToken);
        if (!hasAdminRole)
            throw new InvalidOperationException("An active building-scoped admin assignment is required to close a period.");

        if (await db.PaymentDeposits.AsNoTracking().AnyAsync(
                x => x.PeriodId == periodId && x.BuildingId == buildingId &&
                     x.Status == PaymentDepositStatus.Pending, cancellationToken))
            throw new InvalidOperationException("Resolve all pending deposits before closing the financial period.");

        if (await db.LedgerTransactions.AsNoTracking().AnyAsync(
                x => x.PeriodId == periodId && x.BuildingId == buildingId &&
                     x.Status != LedgerTransactionStatus.Posted &&
                     x.Status != LedgerTransactionStatus.Cancelled, cancellationToken))
            throw new InvalidOperationException("All ledger transactions in the period must be finalized before closing.");

        var now = timeProvider.GetUtcNow().UtcDateTime;
        period.Status = FinancialPeriodStatus.Closed;
        period.ClosedAtUtc = now;
        period.ClosedByAccountId = actorAccountId;
        period.CloseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

        db.AuditEvents.Add(new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = now,
            ActorAccountId = actorAccountId,
            ActorReference = actorAccountId.ToString("D"),
            BuildingId = buildingId,
            EventCategory = "Finance",
            EventType = "FinancialPeriodClosed",
            ResourceType = "FinancialPeriod",
            ResourceReference = periodId.ToString("D"),
            Outcome = 0,
            SafeDetailsJson = JsonSerializer.Serialize(new
            {
                periodId,
                periodKey = period.PeriodKey,
                reason = period.CloseReason
            })
        });

        await db.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }
}
