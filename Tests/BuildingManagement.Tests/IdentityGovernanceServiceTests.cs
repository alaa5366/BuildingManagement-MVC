using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;

namespace BuildingManagement.Tests;

public sealed class IdentityGovernanceServiceTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();

    public IdentityGovernanceServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    // ----------------------------------------------------------------
    // Queries
    // ----------------------------------------------------------------

    [Fact]
    public async Task GetPageAsync_BuildsTheFullInventory()
    {
        var personId = Guid.NewGuid();
        var archivedPersonId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var archivedAccountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Sun Tower", BuildingNumber = "7" });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "b1", Id = "apt1", Number = 3 });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "b1", Id = "apt2", Number = 12 });
            db.Persons.Add(new PersonEntity
            {
                PersonId = personId, DisplayName = "Alice Resident", LegalName = "Alice A",
                PrimaryPhone = "+201000000001", PrimaryEmail = "alice@example.test",
                CreatedAtUtc = DateTime.UtcNow
            });
            db.Persons.Add(new PersonEntity
            {
                PersonId = archivedPersonId, DisplayName = "Bob Archived", IsArchived = true,
                PrimaryPhone = "+201000000002", CreatedAtUtc = DateTime.UtcNow
            });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1, MustChangePin = true,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = archivedAccountId, PersonId = archivedPersonId, AccountStatus = 0,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialHash = "hash"
            });
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialHash = "hash",
                RevokedAtUtc = DateTime.UtcNow
            });
            db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity { AccountId = accountId, IsEnabled = true });
            db.UserRecoveryCodes.Add(new UserRecoveryCodeEntity
            {
                RecoveryCodeId = Guid.NewGuid(), AccountId = accountId, CodeHash = new byte[] { 1 }
            });
            db.UserRecoveryCodes.Add(new UserRecoveryCodeEntity
            {
                RecoveryCodeId = Guid.NewGuid(), AccountId = accountId, CodeHash = new byte[] { 2 },
                UsedAtUtc = DateTime.UtcNow
            });
            db.UserPreferences.Add(new UserPreferenceEntity
            {
                PreferenceId = Guid.NewGuid(), AccountId = accountId, PreferenceKey = "profile.settings.v1"
            });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-5), RecordedAtUtc = DateTime.UtcNow
            });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt2", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-50), ValidToUtc = DateTime.UtcNow.AddDays(-10),
                RecordedAtUtc = DateTime.UtcNow
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "apt1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-5), GrantedAtUtc = DateTime.UtcNow.AddDays(-5)
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = "b1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-5), GrantedAtUtc = DateTime.UtcNow.AddDays(-5),
                RevokedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
                ScopeType = 0, ValidFromUtc = DateTime.UtcNow.AddDays(5), GrantedAtUtc = DateTime.UtcNow.AddDays(-5)
            });
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true
            });
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "custom", DisplayName = "Custom", IsSystemRole = false, IsActive = false
            });
            db.RolePermissions.Add(new RolePermissionEntity { RoleKey = "resident", PermissionKey = "a.read", Effect = 1 });
            db.RolePermissions.Add(new RolePermissionEntity { RoleKey = "resident", PermissionKey = "a.write", Effect = 0 });
            db.AccountPermissionOverrides.Add(new AccountPermissionOverrideEntity
            {
                OverrideId = Guid.NewGuid(), AccountId = accountId, PermissionKey = "a.read",
                ScopeType = 1, ScopeBuildingId = "b1", GrantedAtUtc = DateTime.UtcNow
            });
            db.AccountPermissionOverrides.Add(new AccountPermissionOverrideEntity
            {
                OverrideId = Guid.NewGuid(), AccountId = accountId, PermissionKey = "a.write",
                ScopeType = 1, GrantedAtUtc = DateTime.UtcNow.AddDays(-2), RevokedAtUtc = DateTime.UtcNow
            });
            db.ApartmentAccessGrants.Add(new ApartmentAccessGrantEntity
            {
                GrantId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                GrantType = ApartmentAccessGrantType.Family, PermissionSetKey = "family.v1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1),
                GrantedByAccountId = accountId, Reason = "family"
            });
            db.ApartmentAccessGrants.Add(new ApartmentAccessGrantEntity
            {
                GrantId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                GrantType = ApartmentAccessGrantType.Temporary, PermissionSetKey = "temporary.v1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-9), GrantedAtUtc = DateTime.UtcNow.AddDays(-9),
                GrantedByAccountId = accountId, Reason = "temp", RevokedAtUtc = DateTime.UtcNow
            });
            db.ApartmentOwnerships.Add(new ApartmentOwnershipEntity
            {
                OwnershipId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                OwnershipSharePercent = 100, ValidFromUtc = DateTime.UtcNow.AddDays(-5),
                RecordedAtUtc = DateTime.UtcNow.AddDays(-5), EvidenceReference = "deed"
            });
            db.ApartmentOwnerships.Add(new ApartmentOwnershipEntity
            {
                OwnershipId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt2", PersonId = personId,
                OwnershipSharePercent = 50, ValidFromUtc = DateTime.UtcNow.AddDays(-50),
                ValidToUtc = DateTime.UtcNow.AddDays(-10),
                RecordedAtUtc = DateTime.UtcNow.AddDays(-50), EvidenceReference = "old-deed"
            });
            db.LegacyIdentityMaps.Add(new LegacyIdentityMapEntity
            {
                LegacyIdentityMapId = Guid.NewGuid(), SourceSystem = "firestore", SourceTable = "users",
                SourceKey = "u1", MappingStatus = 2, CreatedAtUtc = DateTime.UtcNow
            });
            db.LegacyIdentityMaps.Add(new LegacyIdentityMapEntity
            {
                LegacyIdentityMapId = Guid.NewGuid(), SourceSystem = "firestore", SourceTable = "users",
                SourceKey = "u2", PersonId = personId, AccountId = accountId, MappingStatus = 1,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            db.PersonPhoneChangeRequests.Add(new PersonPhoneChangeRequestEntity
            {
                RequestId = Guid.NewGuid(), PersonId = personId, BuildingId = "b1", ApartmentId = "apt1",
                PreviousPhone = "+201000000001", RequestedPhone = "+201000000009", Status = 0,
                RequestedAtUtc = DateTime.UtcNow
            });
            db.PersonPhoneChangeRequests.Add(new PersonPhoneChangeRequestEntity
            {
                RequestId = Guid.NewGuid(), PersonId = personId, BuildingId = "b1", ApartmentId = "apt1",
                PreviousPhone = "+201000000001", RequestedPhone = "+201000000008", Status = 1,
                RequestedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            db.PresenceSessions.Add(new PresenceSessionEntity
            {
                PresenceSessionId = Guid.NewGuid(), AccountId = accountId, BuildingId = "b1",
                ApartmentId = "apt1", LastSeenAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            });
            db.PresenceSessions.Add(new PresenceSessionEntity
            {
                PresenceSessionId = Guid.NewGuid(), LegacyUid = "legacy-uid",
                LastSeenAtUtc = DateTime.UtcNow.AddMinutes(-1), ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            });
            db.AuditEvents.Add(new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(), OccurredAtUtc = DateTime.UtcNow,
                EventType = "identity.person.updated", ActorReference = "actor", Outcome = 0
            });
            await db.SaveChangesAsync();
        }

        var page = await CreateService().GetPageAsync();

        Assert.Equal(2, page.PersonCount);
        Assert.Equal(2, page.AccountCount);
        Assert.Equal(1, page.ActiveOccupancyCount);
        Assert.Equal(1, page.ActiveRoleAssignmentCount);
        Assert.Equal(1, page.PendingPhoneChangeCount);
        Assert.Equal("", page.SearchTerm);

        Assert.Equal(2, page.Persons.Count);
        var alice = page.Persons.Single(row => row.PersonId == personId);
        Assert.Equal(accountId, alice.AccountId);
        Assert.Equal(1, alice.ActiveOccupancies);
        Assert.Equal(1, alice.ActiveRoles);
        Assert.False(alice.IsArchived);

        var accountRow = page.Accounts.Single(row => row.AccountId == accountId);
        Assert.Equal(1, accountRow.ActiveCredentials);
        Assert.True(accountRow.TwoFactorEnabled);
        Assert.Equal(1, accountRow.UnusedRecoveryCodes);
        Assert.Equal(1, accountRow.PreferenceCount);

        var securityRow = page.Security.Single(row => row.AccountId == accountId);
        Assert.Equal(2, securityRow.CredentialCount);
        Assert.Equal(1, securityRow.ActiveCredentialCount);
        Assert.Equal(2, securityRow.RecoveryCodeCount);
        Assert.Equal(1, securityRow.UnusedRecoveryCodeCount);

        Assert.Equal(2, page.Occupancies.Count);
        Assert.True(page.Occupancies.Single(row => row.ApartmentId == "apt1").IsCurrent);
        Assert.False(page.Occupancies.Single(row => row.ApartmentId == "apt2").IsCurrent);

        Assert.Equal(3, page.RoleAssignments.Count);
        Assert.Equal("Sun Tower", page.RoleAssignments.Single(row => row.RoleKey == "resident").BuildingName);
        Assert.Equal("3", page.RoleAssignments.Single(row => row.RoleKey == "resident").ApartmentNumber);

        Assert.Equal(2, page.RoleCatalog.Count);
        Assert.Contains(page.RoleCatalog, row => row.Detail == "System role" && row.Status == "Active");
        Assert.Contains(page.RoleCatalog, row => row.Detail == "Custom role" && row.Status == "Inactive");
        Assert.Equal(2, page.PermissionCatalog.Count);
        Assert.Contains(page.PermissionCatalog, row => row.Status == "Allow");
        Assert.Contains(page.PermissionCatalog, row => row.Status == "Deny");
        Assert.Equal(2, page.PermissionOverrides.Count);
        Assert.Contains(page.PermissionOverrides, row => row.Status == "Active");
        Assert.Contains(page.PermissionOverrides, row => row.Status == "Revoked");
        Assert.Equal(2, page.ApartmentAccessGrants.Count);
        Assert.Equal(2, page.OwnershipRecords.Count);
        Assert.Contains(page.OwnershipRecords, row => row.Status == "Open period");
        Assert.Contains(page.OwnershipRecords, row => row.Status == "Historical");
        Assert.Equal(2, page.LegacyMappings.Count);
        Assert.Contains(page.LegacyMappings, row => row.Detail.Contains("unresolved"));
        Assert.Equal(2, page.PhoneChangeRequests.Count);
        Assert.Equal(2, page.PresenceSessions.Count);
        Assert.Contains(page.PresenceSessions, row => row.Title == "Legacy / unknown account");
        Assert.Single(page.AuditEvents);
        Assert.Single(page.Buildings);
        Assert.Equal(2, page.Apartments.Count);
    }

    [Fact]
    public async Task GetPageAsync_FiltersBySearchTerm()
    {
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Sun Tower", BuildingNumber = "7" });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "b1", Id = "apt1", Number = 3 });
            db.Persons.Add(new PersonEntity
            {
                PersonId = personId, DisplayName = "Alice Resident",
                PrimaryPhone = "+201000000001", CreatedAtUtc = DateTime.UtcNow
            });
            db.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Carol Other", CreatedAtUtc = DateTime.UtcNow
            });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "apt1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService();

        var byName = await service.GetPageAsync("Alice", CancellationToken.None);
        Assert.Single(byName.Persons);
        Assert.Single(byName.Accounts);
        Assert.Single(byName.Security);
        Assert.Single(byName.Occupancies);
        Assert.Single(byName.RoleAssignments);
        Assert.Equal("Alice", byName.SearchTerm);

        var byPhone = await service.GetPageAsync("01000000001", CancellationToken.None);
        Assert.Single(byPhone.Persons);
        Assert.Single(byPhone.Accounts);

        var byBuilding = await service.GetPageAsync("Sun Tower", CancellationToken.None);
        Assert.Single(byBuilding.Occupancies);
        Assert.Single(byBuilding.RoleAssignments);

        var byRole = await service.GetPageAsync("resident", CancellationToken.None);
        Assert.Single(byRole.RoleAssignments);

        var blank = await service.GetPageAsync("   ", CancellationToken.None);
        Assert.Equal(2, blank.Persons.Count);
        Assert.Equal("", blank.SearchTerm);
    }

    // ----------------------------------------------------------------
    // Person mutations
    // ----------------------------------------------------------------

    [Fact]
    public async Task UpdatePersonAsync_ValidatesAndUpdates()
    {
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Persons.Add(new PersonEntity
            {
                PersonId = personId, DisplayName = "Old", CreatedAtUtc = DateTime.UtcNow
            });
            db.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Archived", IsArchived = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "old-stamp", CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        Guid archivedId;
        await using (var lookup = new AppDbContext(_options))
        {
            archivedId = (await lookup.Persons.SingleAsync(item => item.IsArchived)).PersonId;
        }
        var service = CreateService();

        Assert.False((await service.UpdatePersonAsync(personId, "x", null, null, null, Guid.NewGuid(), default)).Success);
        Assert.False((await service.UpdatePersonAsync(Guid.NewGuid(), "Valid", null, null, null, Guid.NewGuid(), default)).Success);
        Assert.False((await service.UpdatePersonAsync(archivedId, "Valid", null, null, null, Guid.NewGuid(), default)).Success);

        var result = await service.UpdatePersonAsync(personId, "  New Name  ", new string('l', 250),
            "+201000000001", "new@example.test", Guid.NewGuid(), default);

        Assert.True(result.Success);
        await using var verify = new AppDbContext(_options);
        var person = await verify.Persons.SingleAsync(item => item.PersonId == personId);
        Assert.Equal("New Name", person.DisplayName);
        Assert.Equal(200, person.LegalName!.Length);
        Assert.Equal("+201000000001", person.PrimaryPhone);
        Assert.NotNull(person.UpdatedAtUtc);
        Assert.NotEqual("old-stamp", (await verify.UserAccounts.SingleAsync(item => item.AccountId == accountId)).SecurityStamp);
        _audit.Verify(logger => logger.LogAsync("identity.person.updated", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), "superadmin", It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task SetPersonArchivedAsync_ChecksDependenciesBeforeArchiving()
    {
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Person", CreatedAtUtc = DateTime.UtcNow });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService();

        Assert.False((await service.SetPersonArchivedAsync(Guid.NewGuid(), true, Guid.NewGuid(), default)).Success);
        Assert.True((await service.SetPersonArchivedAsync(personId, false, Guid.NewGuid(), default)).Success);
        Assert.False((await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default)).Success);

        await using (var db = new AppDbContext(_options))
        {
            db.ApartmentOccupancies.RemoveRange(db.ApartmentOccupancies);
            db.ApartmentOwnerships.Add(new ApartmentOwnershipEntity
            {
                OwnershipId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        Assert.False((await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default)).Success);

        await using (var db = new AppDbContext(_options))
        {
            db.ApartmentOwnerships.RemoveRange(db.ApartmentOwnerships);
            db.ApartmentAccessGrants.Add(new ApartmentAccessGrantEntity
            {
                GrantId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        Assert.False((await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default)).Success);

        await using (var db = new AppDbContext(_options))
        {
            db.ApartmentAccessGrants.RemoveRange(db.ApartmentAccessGrants);
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
                ScopeType = 1, ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        Assert.False((await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default)).Success);

        await using (var db = new AppDbContext(_options))
        {
            db.UserRoleAssignments.RemoveRange(db.UserRoleAssignments);
            db.AccountPermissionOverrides.Add(new AccountPermissionOverrideEntity
            {
                OverrideId = Guid.NewGuid(), AccountId = accountId, PermissionKey = "a.read",
                GrantedAtUtc = DateTime.UtcNow, ValidFromUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        Assert.False((await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default)).Success);

        await using (var db = new AppDbContext(_options))
        {
            db.AccountPermissionOverrides.RemoveRange(db.AccountPermissionOverrides);
            db.PresenceSessions.Add(new PresenceSessionEntity
            {
                PresenceSessionId = Guid.NewGuid(), AccountId = accountId, Status = 0,
                LastSeenAtUtc = DateTime.UtcNow, ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
            });
            await db.SaveChangesAsync();
        }

        var archived = await service.SetPersonArchivedAsync(personId, true, Guid.NewGuid(), default);
        Assert.True(archived.Success);
        await using (var db = new AppDbContext(_options))
        {
            var person = await db.Persons.SingleAsync();
            Assert.True(person.IsArchived);
            Assert.NotNull(person.ArchivedAtUtc);
            Assert.Equal(0, (await db.UserAccounts.SingleAsync()).AccountStatus);
            var session = await db.PresenceSessions.SingleAsync();
            Assert.Equal((byte)2, session.Status);
            Assert.NotNull(session.EndedAtUtc);
        }

        Assert.True((await service.SetPersonArchivedAsync(personId, false, Guid.NewGuid(), default)).Success);
        await using (var db = new AppDbContext(_options))
        {
            Assert.False((await db.Persons.SingleAsync()).IsArchived);
        }
    }

    // ----------------------------------------------------------------
    // Occupancy
    // ----------------------------------------------------------------

    [Fact]
    public async Task EndOccupancyAsync_ValidatesAndEndsThePeriod()
    {
        var occupancyId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Resident", CreatedAtUtc = DateTime.UtcNow });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = occupancyId, BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-10), RecordedAtUtc = DateTime.UtcNow
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "apt1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-10), GrantedAtUtc = DateTime.UtcNow.AddDays(-10)
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService();
        var actor = Guid.NewGuid();

        Assert.False((await service.EndOccupancyAsync(Guid.NewGuid(), DateTime.UtcNow.AddMinutes(-1), actor, default)).Success);
        Assert.False((await service.EndOccupancyAsync(occupancyId, DateTime.UtcNow.AddDays(1), actor, default)).Success);
        Assert.False((await service.EndOccupancyAsync(occupancyId, DateTime.UtcNow.AddDays(-20), actor, default)).Success);

        var result = await service.EndOccupancyAsync(occupancyId, DateTime.UtcNow.AddHours(-1), actor, default);

        Assert.True(result.Success);
        await using var verify = new AppDbContext(_options);
        Assert.NotNull((await verify.ApartmentOccupancies.SingleAsync()).ValidToUtc);
        var assignment = await verify.UserRoleAssignments.SingleAsync();
        Assert.NotNull(assignment.RevokedAtUtc);
        Assert.NotNull(assignment.ValidToUtc);
        Assert.Equal(actor, assignment.RevokedByAccountId);
        Assert.NotEqual("stamp", (await verify.UserAccounts.SingleAsync()).SecurityStamp);
    }

    [Fact]
    public async Task EndOccupancyAsync_RejectsAlreadyEndedRecords()
    {
        var occupancyId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = occupancyId, BuildingId = "b1", ApartmentId = "apt1", PersonId = Guid.NewGuid(),
                ValidFromUtc = DateTime.UtcNow.AddDays(-10), ValidToUtc = DateTime.UtcNow.AddDays(-5),
                RecordedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var result = await CreateService().EndOccupancyAsync(
            occupancyId, DateTime.UtcNow.AddDays(-6), Guid.NewGuid(), default);

        Assert.False(result.Success);
        Assert.Contains("منتهٍ بالفعل", result.Message);
    }

    // ----------------------------------------------------------------
    // Role grants
    // ----------------------------------------------------------------

    [Fact]
    public async Task GrantRoleAsync_RejectsInvalidRequests()
    {
        var accountId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Persons.Add(new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Admin", CreatedAtUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        Guid personId;
        await using (var db = new AppDbContext(_options))
        {
            personId = (await db.Persons.SingleAsync()).PersonId;
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "admin", DisplayName = "Admin", IsSystemRole = false, IsActive = true
            });
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Tower", BuildingNumber = "1" });
            await db.SaveChangesAsync();
        }
        var service = CreateService();
        var actor = Guid.NewGuid();
        var from = DateTime.UtcNow;

        async Task<bool> Attempt(string role, byte scope, string? building, string? apartment,
            DateTime? to = null, Guid? account = null, string reason = "valid reason")
            => (await service.GrantRoleAsync(account ?? accountId, role, scope, building, apartment,
                from, to, reason, actor, default)).Success;

        Assert.False(await Attempt("", 1, "b1", null));
        Assert.False(await Attempt("admin", 1, "b1", null, reason: "ab"));
        Assert.False(await Attempt("admin", 0, "b1", null));
        Assert.False(await Attempt("admin", 1, null, null));
        Assert.False(await Attempt("admin", 2, "b1", null));
        Assert.False(await Attempt("superadmin", 1, "b1", null));
        Assert.False(await Attempt("admin", 1, "b1", null, account: Guid.NewGuid()));
        Assert.False(await Attempt("missing", 1, "b1", null));
        Assert.False(await Attempt("admin", 1, "missing", null));
        Assert.False(await Attempt("admin", 2, "b1", "missing"));
        Assert.False(await Attempt("resident", 1, "b1", null));
        Assert.False(await Attempt("admin", 2, "b1", "apt1"));
        Assert.False(await Attempt("admin", 1, "b1", null, to: from.AddDays(-1)));
    }

    [Fact]
    public async Task GrantRoleAsync_CreatesScopedAssignments()
    {
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Person", CreatedAtUtc = DateTime.UtcNow });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "stamp", CreatedAtUtc = DateTime.UtcNow
            });
            db.RoleDefinitions.Add(new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Admin", IsActive = true });
            db.RoleDefinitions.Add(new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsActive = true });
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Tower", BuildingNumber = "1" });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "b1", Id = "apt1", Number = 1 });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "apt1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService();
        var actor = Guid.NewGuid();

        var admin = await service.GrantRoleAsync(accountId, "ADMIN", 1, "b1", null,
            DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(30), "  admin grant  ", actor, default);
        var resident = await service.GrantRoleAsync(accountId, "resident", 2, "b1", "apt1",
            DateTime.UtcNow.AddDays(-1), null, "resident grant", actor, default);
        var overlapping = await service.GrantRoleAsync(accountId, "admin", 1, "b1", null,
            DateTime.UtcNow, null, "overlap", actor, default);

        Assert.True(admin.Success);
        Assert.True(resident.Success);
        Assert.False(overlapping.Success);
        await using var verify = new AppDbContext(_options);
        Assert.Equal(2, await verify.UserRoleAssignments.CountAsync());
        var adminAssignment = await verify.UserRoleAssignments.SingleAsync(item => item.RoleKey == "admin");
        Assert.Equal("admin grant", adminAssignment.GrantReason);
        Assert.Equal(actor, adminAssignment.GrantedByAccountId);
    }

    [Fact]
    public async Task RevokeRoleAsync_ValidatesAndRevokes()
    {
        var assignmentId = Guid.NewGuid();
        var superAdminAssignmentId = Guid.NewGuid();
        var revokedAssignmentId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = assignmentId, AccountId = Guid.NewGuid(), RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = "b1",
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = superAdminAssignmentId, AccountId = Guid.NewGuid(), RoleKey = "superadmin",
                ScopeType = 0,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = revokedAssignmentId, AccountId = Guid.NewGuid(), RoleKey = "resident",
                ScopeType = 2,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1),
                RevokedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService();
        var actor = Guid.NewGuid();

        Assert.False((await service.RevokeRoleAsync(assignmentId, "ab", actor, default)).Success);
        Assert.False((await service.RevokeRoleAsync(Guid.NewGuid(), "valid reason", actor, default)).Success);
        Assert.False((await service.RevokeRoleAsync(superAdminAssignmentId, "valid reason", actor, default)).Success);
        Assert.True((await service.RevokeRoleAsync(revokedAssignmentId, "valid reason", actor, default)).Success);

        var result = await service.RevokeRoleAsync(assignmentId, "no longer needed", actor, default);

        Assert.True(result.Success);
        await using var verify = new AppDbContext(_options);
        var assignment = await verify.UserRoleAssignments.SingleAsync(item => item.RoleAssignmentId == assignmentId);
        Assert.NotNull(assignment.RevokedAtUtc);
        Assert.Equal(actor, assignment.RevokedByAccountId);
        Assert.Equal("no longer needed", assignment.RevocationReason);
    }

    private IdentityGovernanceService CreateService() => new(new TestDbContextFactory(_options), _audit.Object);

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
