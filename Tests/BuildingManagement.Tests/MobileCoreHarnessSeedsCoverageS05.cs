using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>Baseline tenant, building, identity, entitlement and finance rows for the S05 harness.</summary>
internal sealed partial class MobileCoreHarnessCoverageS05
{
    private static void SeedBaseline(AppDbContext db)
    {
        var now = DateTime.UtcNow;
        var planId = Guid.Parse("66666666-6666-6666-6666-666666666666");
        db.Tenants.Add(new TenantEntity
        {
            TenantId = TenantId, TenantKey = "s05", Name = "S05 Tenant",
            Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId, Name = "S05 Tower", BuildingNumber = "5", TenantId = TenantId, AdminPin = "1234"
        });
        db.BuildingSettings.Add(new BuildingSettingsEntity
        {
            BuildingId = BuildingId, DisplayName = "S05 Tower", Currency = "EGP"
        });
        db.Apartments.AddRange(
            new ApartmentEntity { Id = ApartmentId, BuildingId = BuildingId, Number = 1 },
            new ApartmentEntity { Id = SecondApartmentId, BuildingId = BuildingId, Number = 2 },
            new ApartmentEntity { Id = ClosedApartmentId, BuildingId = BuildingId, Number = 3, IsClosed = true });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = TenantId, PlanId = planId,
            Status = SubscriptionStatus.Active, StartedAtUtc = now.AddDays(-10),
            CurrentPeriodStartUtc = now.AddDays(-10), CurrentPeriodEndUtc = now.AddDays(20),
            CreatedAtUtc = now
        });
        foreach (var feature in new[] { "maintenance", "notifications", "expenses" })
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = feature, IsEnabled = true
            });

        db.Persons.AddRange(
            new PersonEntity { PersonId = AdminPersonId, DisplayName = "Admin" },
            new PersonEntity { PersonId = ResidentPersonId, DisplayName = "Resident" });
        db.UserAccounts.AddRange(
            new UserAccountEntity
            {
                AccountId = AdminAccountId, PersonId = AdminPersonId, AccountStatus = 1,
                SecurityStamp = SecurityStamp, NormalizedEmail = AdminEmail.ToUpperInvariant(), CreatedAtUtc = now
            },
            new UserAccountEntity
            {
                AccountId = ResidentAccountId, PersonId = ResidentPersonId, AccountStatus = 1,
                SecurityStamp = SecurityStamp, NormalizedEmail = ResidentEmail.ToUpperInvariant(), CreatedAtUtc = now
            });
        db.TenantMemberships.AddRange(
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = TenantId, AccountId = AdminAccountId,
                Role = TenantMembershipRole.Administrator, Status = TenantMembershipStatus.Active, CreatedAtUtc = now
            },
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = TenantId, AccountId = ResidentAccountId,
                Role = TenantMembershipRole.Owner, Status = TenantMembershipStatus.Active, CreatedAtUtc = now
            });
        db.RoleDefinitions.AddRange(
            new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Admin", IsSystemRole = true, IsActive = true },
            new RoleDefinitionEntity { RoleKey = "building-admin", DisplayName = "Building Admin", IsSystemRole = true, IsActive = true },
            new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true });
        foreach (var permission in new[] { "maintenance.manage", "notification.dispatch", "expense.post" })
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "admin", PermissionKey = permission, Effect = (byte)AuthorizationEffect.Allow
            });
        db.UserRoleAssignments.AddRange(
            new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = AdminAccountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = BuildingId, ValidFromUtc = now.AddDays(-30), GrantedAtUtc = now.AddDays(-30)
            },
            new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = AdminAccountId, RoleKey = "building-admin",
                ScopeType = 1, ScopeBuildingId = BuildingId, ValidFromUtc = now.AddDays(-30), GrantedAtUtc = now.AddDays(-30)
            },
            new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = ResidentAccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = BuildingId, ScopeApartmentId = ApartmentId,
                ValidFromUtc = now.AddDays(-30), GrantedAtUtc = now.AddDays(-30)
            });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = ApartmentId,
            PersonId = ResidentPersonId, ValidFromUtc = now.AddDays(-30), RecordedAtUtc = now.AddDays(-30)
        });

        var periodStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = Guid.NewGuid(), BuildingId = BuildingId, PeriodKey = CurrentMonthKey,
            TimeZoneId = "UTC", Status = FinancialPeriodStatus.Open,
            StartsAtUtc = periodStart, EndsAtUtc = periodStart.AddMonths(1), CreatedAtUtc = now
        });
        db.FinancialCategories.AddRange(
            new FinancialCategoryEntity
            {
                BuildingId = BuildingId, Id = "cat-maint", Kind = "expense", Name = "صيانة عامة",
                IsActive = true, SortOrder = 1
            },
            new FinancialCategoryEntity
            {
                BuildingId = BuildingId, Id = "cat-other", Kind = "expense", Name = "Other",
                IsActive = true, SortOrder = 2
            });
    }

    /// <summary>Adds one notification message with a single recipient and returns its message id.</summary>
    public static Guid AddNotification(
        AppDbContext db, byte recipientType = 1, string? apartmentId = ApartmentId,
        string origin = "info", bool read = false, DateTime? createdAt = null)
    {
        var messageId = Guid.NewGuid();
        var recipient = new NotificationRecipientEntity
        {
            RecipientId = Guid.NewGuid(),
            MessageId = messageId,
            RecipientType = recipientType,
            RecipientReference = apartmentId ?? "admin",
            ApartmentId = apartmentId,
            CreatedAtUtc = createdAt ?? DateTime.UtcNow
        };
        if (read)
            recipient.ReadState = new NotificationReadStateEntity
            {
                ReadStateId = Guid.NewGuid(),
                RecipientId = recipient.RecipientId,
                ReadAtUtc = DateTime.UtcNow
            };
        db.NotificationMessages.Add(new NotificationMessageEntity
        {
            MessageId = messageId,
            BuildingId = BuildingId,
            Title = "Title " + origin,
            Body = "Body",
            Channel = 0,
            Origin = origin,
            CreatedAtUtc = createdAt ?? DateTime.UtcNow,
            Recipients = [recipient]
        });
        return messageId;
    }

    /// <summary>Adds one maintenance request and returns its request id.</summary>
    public static Guid AddMaintenanceRequest(
        AppDbContext db, string title = "Leaking pipe", byte status = 0,
        string? apartmentId = ApartmentId, DateTime? createdAt = null)
    {
        var requestId = Guid.NewGuid();
        db.MaintenanceRequests.Add(new MaintenanceRequestEntity
        {
            RequestId = requestId,
            BuildingId = BuildingId,
            ApartmentId = apartmentId,
            Title = title,
            Description = "Description",
            Status = status,
            Priority = 2,
            RequestedByReference = ResidentAccountId.ToString("D"),
            CreatedAtUtc = createdAt ?? DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
        return requestId;
    }

    /// <summary>Adds a posted expense transaction whose source key is the maintenance request id.</summary>
    public static void AddPostedExpenseTransaction(AppDbContext db, Guid requestId)
    {
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = Guid.NewGuid(),
            PeriodId = Guid.NewGuid(),
            BuildingId = BuildingId,
            Kind = LedgerTransactionKind.Expense,
            Status = LedgerTransactionStatus.Posted,
            SourceSystem = "application",
            SourceType = "Expense",
            SourceKey = requestId.ToString("D"),
            CreatedAtUtc = DateTime.UtcNow,
            PostedAtUtc = DateTime.UtcNow
        });
    }
}
