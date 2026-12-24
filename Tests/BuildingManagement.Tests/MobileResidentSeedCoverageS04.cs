using BuildingManagementMvc.Data.Entities;

namespace BuildingManagement.Tests;

/// <summary>Seeds resident occupancy records for the S04 mobile resident endpoint tests.</summary>
internal static class MobileResidentSeedCoverageS04
{
    internal static async Task<Guid> SeedAsync(
        MobileBuildingManagementHarnessCoverageS04 harness,
        string buildingId = MobileBuildingManagementHarnessCoverageS04.BuildingId,
        string apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId,
        string name = "Resident One",
        int? accountStatus = 1,
        bool withRole = true)
    {
        await using var db = harness.DbFactory.CreateDbContext();
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        var occupancyId = Guid.NewGuid();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = name, PrimaryPhone = "01000000010", CreatedAtUtc = now
        });
        Guid? accountId = null;
        if (accountStatus.HasValue)
        {
            var account = new UserAccountEntity
            {
                AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = (byte)accountStatus.Value,
                SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = now
            };
            accountId = account.AccountId;
            db.UserAccounts.Add(account);
        }

        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = occupancyId, BuildingId = buildingId, ApartmentId = apartmentId,
            PersonId = personId, OccupancyType = 2, IsPrimary = true,
            ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now
        });
        if (accountId.HasValue && withRole)
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId.Value, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = buildingId, ScopeApartmentId = apartmentId,
                ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
            });
        await db.SaveChangesAsync();
        return occupancyId;
    }
}
