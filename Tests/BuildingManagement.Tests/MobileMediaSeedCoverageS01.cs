using System.Text;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Seeding half of <see cref="MobileMediaHarnessCoverageS01"/>: one fully authorized admin
/// context (account, person, tenant, plan feature, role grant) plus DVR/camera inventory and
/// credential rows written to the in-memory database.
/// </summary>
internal sealed partial class MobileMediaHarnessCoverageS01
{
    public async Task SeedAdminContextAsync()
    {
        var now = DateTime.UtcNow;
        await using var db = await Factory.CreateDbContextAsync();
        db.Persons.Add(new PersonEntity { PersonId = PersonId, DisplayName = "Coverage Admin", IsArchived = false, CreatedAtUtc = now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = AccountId, PersonId = PersonId, AccountStatus = 1, SecurityStamp = SecurityStamp,
            NormalizedEmail = AdminEmail.ToUpperInvariant(), CreatedAtUtc = now
        });
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Coverage Tower", BuildingNumber = "S01", TenantId = TenantId });
        db.Tenants.Add(new TenantEntity { TenantId = TenantId, TenantKey = "coverage-s01", Name = "Coverage Tenant", Status = TenantStatus.Active, CreatedAtUtc = now });
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(), TenantId = TenantId, AccountId = AccountId,
            Role = TenantMembershipRole.Owner, Status = TenantMembershipStatus.Active, CreatedAtUtc = now
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity { PlanId = PlanId, Code = "coverage-s01", Name = "Coverage", CreatedAtUtc = now });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = TenantId, PlanId = PlanId,
            Status = SubscriptionStatus.Active, StartedAtUtc = now.AddDays(-30),
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(30), CreatedAtUtc = now.AddDays(-30)
        });
        db.PlanFeatures.Add(new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = PlanId, FeatureKey = "dvr_cctv", IsEnabled = true });
        db.RoleDefinitions.Add(new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Administrator", IsActive = true });
        db.RolePermissions.Add(new RolePermissionEntity { RoleKey = "admin", PermissionKey = "dvrs.manage", Effect = 1 });
        db.RolePermissions.Add(new RolePermissionEntity { RoleKey = "admin", PermissionKey = "cameras.manage", Effect = 1 });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = AccountId, RoleKey = "admin", ScopeType = 1,
            ScopeBuildingId = BuildingId, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    public async Task AddDvrAsync(bool deviceActive = true, bool cameraActive = true,
        string buildingId = BuildingId, bool withCamera = true)
    {
        var now = DateTime.UtcNow;
        var deviceId = Guid.NewGuid();
        var channelId = Guid.NewGuid();
        await using var db = await Factory.CreateDbContextAsync();
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId, BuildingId = buildingId, Name = "Gate DVR", HostAddress = DvrHost,
            Port = DvrPort, Brand = "Hikvision", Username = "admin", IsActive = deviceActive, CreatedAtUtc = now
        });
        if (withCamera)
        {
            db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
            {
                ChannelId = channelId, MediaDeviceId = deviceId, BuildingId = buildingId, Name = "Lobby",
                ChannelNumber = 1, RtspPath = "Streaming/Channels/101", IsActive = cameraActive, CreatedAtUtc = now
            });
        }
        await db.SaveChangesAsync();
        DeviceId = deviceId;
        CameraId = channelId;
    }

    public async Task<Guid> AddCameraAsync(int channel = 2, string name = "Stairwell",
        bool isActive = true, string rtspPath = "Streaming/Channels/201")
    {
        var channelId = Guid.NewGuid();
        await using var db = await Factory.CreateDbContextAsync();
        db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
        {
            ChannelId = channelId, MediaDeviceId = DeviceId, BuildingId = BuildingId, Name = name,
            ChannelNumber = channel, RtspPath = rtspPath, IsActive = isActive, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return channelId;
    }

    public async Task AddCredentialAsync(string password)
    {
        var secretId = Guid.NewGuid();
        await using var db = await Factory.CreateDbContextAsync();
        db.ProtectedIntegrationSecrets.Add(new ProtectedIntegrationSecretEntity
        {
            SecretId = secretId, ScopeType = 1, ScopeReference = DeviceIdText, Provider = "media-dvr",
            SecretName = "Password", Ciphertext = Encoding.UTF8.GetBytes(Encryption.Encrypt(password)),
            KeyVersion = "application-secret-v1", CreatedAtUtc = DateTime.UtcNow
        });
        db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
        {
            CredentialReferenceId = Guid.NewGuid(), BuildingId = BuildingId, DvrLegacyId = DeviceIdText,
            VaultProvider = "ProtectedIntegrationSecrets", VaultSecretReference = secretId.ToString("D"),
            KeyVersion = "application-secret-v1", CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    public async Task DisableDvrFeatureAsync()
    {
        await using var db = await Factory.CreateDbContextAsync();
        db.PlanFeatures.RemoveRange(db.PlanFeatures);
        await db.SaveChangesAsync();
    }
}
