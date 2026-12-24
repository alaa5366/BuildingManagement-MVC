using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>Canonical identity seeded into the S19 InMemory database.</summary>
internal sealed record SeededAccountCoverageS19(
    Guid AccountId, Guid PersonId, string Phone, string Pin, string SecurityStamp);

/// <summary>Building, floor and apartment identifiers seeded into the S19 InMemory database.</summary>
internal sealed record SeededBuildingCoverageS19(string BuildingId, string FloorId, string ApartmentId);

/// <summary>Seeds the identity, building and tenant rows the S19 AccountController tests sign in against.</summary>
internal sealed partial class AccountControllerFixtureCoverageS19
{
    public async Task<SeededBuildingCoverageS19> SeedBuildingAsync(
        string buildingId = "building-1", string floorId = "floor-1", string apartmentId = "apt-1",
        Guid? tenantId = null, int apartmentNumber = 101)
    {
        await using var db = await CreateDbContextAsync();
        db.Buildings.Add(new BuildingEntity
        {
            Id = buildingId,
            Name = "Tower " + buildingId,
            BuildingNumber = "BLD-" + buildingId,
            TenantId = tenantId,
            CreatedAt = DateTime.UtcNow
        });
        db.Floors.Add(new FloorEntity
        {
            BuildingId = buildingId, Id = floorId, Label = "Ground", SortOrder = 0
        });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = buildingId, Id = apartmentId, FloorId = floorId,
            Number = apartmentNumber, Owner = "Owner"
        });
        await db.SaveChangesAsync();
        return new SeededBuildingCoverageS19(buildingId, floorId, apartmentId);
    }

    public async Task<Guid> SeedTenantAsync(string name = "Tenant One")
    {
        var tenantId = Guid.NewGuid();
        await using var db = await CreateDbContextAsync();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "tenant-" + tenantId.ToString("N"),
            Name = name,
            Status = TenantStatus.Active,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return tenantId;
    }

    public async Task<SeededAccountCoverageS19> SeedAccountAsync(
        string phone, string pin, string displayName = "User", bool mustChangePin = false,
        string? email = null, Guid? accountId = null, Guid? personId = null)
    {
        var now = DateTime.UtcNow;
        var seededAccountId = accountId ?? Guid.NewGuid();
        var seededPersonId = personId ?? Guid.NewGuid();
        var securityStamp = "stamp-" + seededAccountId.ToString("N");
        await using var db = await CreateDbContextAsync();
        db.Persons.Add(new PersonEntity
        {
            PersonId = seededPersonId,
            DisplayName = displayName,
            PrimaryPhone = string.IsNullOrWhiteSpace(phone) ? null : AuthHelpers.NormalizePhone(phone),
            PrimaryEmail = email,
            CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = seededAccountId,
            PersonId = seededPersonId,
            AccountStatus = 1,
            MustChangePin = mustChangePin,
            NormalizedEmail = email?.Trim().ToUpperInvariant(),
            SecurityStamp = securityStamp,
            CreatedAtUtc = now
        });
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(),
            AccountId = seededAccountId,
            CredentialType = 0,
            CredentialHash = new BcryptPasswordHasher().HashPin(pin),
            HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
        return new SeededAccountCoverageS19(
            seededAccountId, seededPersonId, AuthHelpers.NormalizePhone(phone), pin, securityStamp);
    }

    public async Task AddRoleAssignmentAsync(
        Guid accountId, string roleKey, byte scopeType,
        string? buildingId = null, string? apartmentId = null)
    {
        var now = DateTime.UtcNow;
        await using var db = await CreateDbContextAsync();
        if (!await db.RoleDefinitions.AnyAsync(item => item.RoleKey == roleKey))
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = roleKey, DisplayName = roleKey, IsSystemRole = true, IsActive = true
            });
        }

        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = roleKey,
            ScopeType = scopeType,
            ScopeBuildingId = buildingId,
            ScopeApartmentId = apartmentId,
            ValidFromUtc = now.AddMinutes(-5),
            GrantedAtUtc = now.AddMinutes(-5),
            GrantReason = "S19 coverage seed"
        });
        await db.SaveChangesAsync();
    }

    public async Task AddOccupancyAsync(Guid personId, string buildingId, string apartmentId)
    {
        var now = DateTime.UtcNow;
        await using var db = await CreateDbContextAsync();
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = buildingId,
            ApartmentId = apartmentId,
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = true,
            ValidFromUtc = now.AddMinutes(-5),
            RecordedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    public async Task AddTenantMembershipAsync(
        Guid tenantId, Guid accountId, TenantMembershipRole role = TenantMembershipRole.BillingManager)
    {
        var now = DateTime.UtcNow;
        await using var db = await CreateDbContextAsync();
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(),
            TenantId = tenantId,
            AccountId = accountId,
            Role = role,
            Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now,
            JoinedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    public async Task<SeededAccountCoverageS19> SeedResidentAsync(
        string buildingId, string apartmentId, string phone = "01000000001",
        string pin = "111111", bool mustChangePin = false)
    {
        var account = await SeedAccountAsync(phone, pin, "Resident", mustChangePin);
        await AddRoleAssignmentAsync(account.AccountId, "resident", 2, buildingId, apartmentId);
        await AddOccupancyAsync(account.PersonId, buildingId, apartmentId);
        return account;
    }

    public async Task<SeededAccountCoverageS19> SeedAdminAsync(
        string buildingId, string phone = "01000000002", string pin = "222222",
        bool mustChangePin = false)
    {
        var account = await SeedAccountAsync(phone, pin, "Admin", mustChangePin, "admin@example.test");
        await AddRoleAssignmentAsync(account.AccountId, "admin", 1, buildingId);
        return account;
    }

    public async Task<SeededAccountCoverageS19> SeedTenantBillingAsync(
        Guid tenantId, string phone = "01000000003", string pin = "333333",
        bool mustChangePin = false,
        TenantMembershipRole role = TenantMembershipRole.BillingManager)
    {
        var account = await SeedAccountAsync(
            phone, pin, "Tenant Billing", mustChangePin, "billing@example.test");
        await AddTenantMembershipAsync(tenantId, account.AccountId, role);
        return account;
    }

    public async Task<SeededAccountCoverageS19> SeedSuperAdminAsync(
        string email, string password = "SuperSecret-1234")
    {
        var account = await SeedAccountAsync("", password, "Super Admin", email: email);
        await AddRoleAssignmentAsync(account.AccountId, "superadmin", 0);
        return account;
    }
}
