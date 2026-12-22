using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class SettingsServiceUpdatesTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";

    // ----------------------------------------------------------------
    // Global settings
    // ----------------------------------------------------------------

    [Fact]
    public async Task SaveGlobalAsync_CreatesSettingsAndEncryptedSecrets()
    {
        var factory = CreateFactory();
        var audit = CreateAudit();
        var service = CreateService(factory, audit.Object);

        await service.SaveGlobalAsync(new GlobalSettings
        {
            AppName = "  My App  ",
            DefaultLanguage = " en ",
            WhatsappApiToken = " token ",
            WhatsappPhoneId = " phone ",
            CloudinaryCloudName = " cloud ",
            CloudinaryApiKey = " key ",
            FeatureFlags = new FeatureFlags { EnablePolls = false },
            Security = new SecuritySettings { SessionTimeoutDays = 0, MaxPinAttempts = 500 }
        }, "user-1");

        await using var db = await factory.CreateDbContextAsync();
        var settings = await db.GlobalApplicationSettings.SingleAsync();
        Assert.Equal("My App", settings.AppName);
        Assert.Equal("en", settings.DefaultLanguage);
        Assert.False(settings.EnablePolls);
        Assert.Equal(1, settings.SessionTimeoutDays);
        Assert.Equal(100, settings.MaxPinAttempts);
        Assert.Equal("user-1", settings.UpdatedByReference);
        Assert.Equal(4, await db.ProtectedIntegrationSecrets.CountAsync());
        Assert.All(await db.ProtectedIntegrationSecrets.ToListAsync(), secret => Assert.NotEmpty(secret.Ciphertext));

        audit.Verify(logger => logger.LogAsync("settings.global.update", It.IsAny<string?>(),
            It.IsAny<string?>(), "user-1", "superadmin", It.IsAny<object?>(), "warning"), Times.Once);
    }

    [Fact]
    public async Task SaveGlobalAsync_ReusesExistingRowsAndRevokesEmptiedSecrets()
    {
        var factory = CreateFactory();
        var service = CreateService(factory);
        await service.SaveGlobalAsync(new GlobalSettings
        {
            WhatsappApiToken = "token",
            WhatsappPhoneId = "phone",
            CloudinaryCloudName = "cloud",
            CloudinaryApiKey = "key"
        }, "user-1");

        await service.SaveGlobalAsync(new GlobalSettings
        {
            AppName = "",
            DefaultLanguage = "",
            WhatsappApiToken = "token",
            WhatsappPhoneId = "",
            CloudinaryCloudName = "",
            CloudinaryApiKey = ""
        }, "user-2");

        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.GlobalApplicationSettings.ToListAsync());
        var settings = await db.GlobalApplicationSettings.SingleAsync();
        Assert.Equal("نظام إدارة العمارات", settings.AppName);
        Assert.Equal("ar", settings.DefaultLanguage);
        var secrets = await db.ProtectedIntegrationSecrets.ToListAsync();
        Assert.Equal(4, secrets.Count);
        Assert.Equal(3, secrets.Count(secret => secret.RevokedAtUtc is not null));
        Assert.NotNull(secrets.Single(secret => secret.SecretName == "ApiToken").RotatedAtUtc);
    }

    [Fact]
    public async Task GetGlobalAsync_ReturnsDefaultsAndPersistsTheRow()
    {
        var factory = CreateFactory();
        var service = CreateService(factory);

        var first = await service.GetGlobalAsync();
        var second = await service.GetGlobalAsync();

        Assert.Equal("نظام إدارة العمارات", first.AppName);
        Assert.Equal("ar", second.DefaultLanguage);
        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.GlobalApplicationSettings.ToListAsync());
    }

    [Fact]
    public async Task SaveGlobalMobileAsync_KeepsStoredSecretsWhenOverridesAreBlank()
    {
        var factory = CreateFactory();
        var service = CreateService(factory);
        await service.SaveGlobalAsync(new GlobalSettings
        {
            WhatsappApiToken = "token",
            CloudinaryCloudName = "cloud"
        }, "user-1");

        await service.SaveGlobalMobileAsync(new GlobalSettings(), "user-2", whatsappPhoneId: "phone");

        var settings = await service.GetGlobalAsync();
        Assert.Equal("token", settings.WhatsappApiToken);
        Assert.Equal("cloud", settings.CloudinaryCloudName);
        Assert.Equal("phone", settings.WhatsappPhoneId);
    }

    // ----------------------------------------------------------------
    // Building settings
    // ----------------------------------------------------------------

    [Fact]
    public async Task SaveBuildingAsync_CreatesThenUpdatesTheSameRow()
    {
        var factory = CreateFactory();
        var audit = CreateAudit();
        var service = CreateService(factory, audit.Object);

        await service.SaveBuildingAsync(BuildingId, new BuildingSettings
        {
            DisplayName = "First",
            Address = "Street 1",
            WhatsappNumber = "01000000001",
            InvoiceDayOfMonth = 3,
            ExpenseDistribution = "equal",
            VotingQuorumPercent = 60,
            Currency = "EGP"
        }, "user-1", "admin");

        await service.SaveBuildingAsync(BuildingId, new BuildingSettings
        {
            DisplayName = "Second",
            Address = "Street 2",
            WhatsappNumber = "01000000002",
            InvoiceDayOfMonth = 9,
            ExpenseDistribution = "area",
            VotingQuorumPercent = 75,
            Currency = "USD"
        }, "user-2", "admin");

        await using var db = await factory.CreateDbContextAsync();
        var row = await db.BuildingSettings.SingleAsync();
        Assert.Equal("Second", row.DisplayName);
        Assert.Equal("Street 2", row.Address);
        Assert.Equal(9, row.InvoiceDayOfMonth);
        Assert.Equal("area", row.ExpenseDistribution);
        Assert.Equal(75, row.VotingQuorumPercent);
        Assert.Equal("USD", row.Currency);
        Assert.Equal("user-2", row.UpdatedBy);
        audit.Verify(logger => logger.LogAsync("settings.building.update", BuildingId,
            It.IsAny<string?>(), "user-1", "admin", It.IsAny<object?>(), "warning"), Times.Once);
    }

    // ----------------------------------------------------------------
    // Own settings
    // ----------------------------------------------------------------

    [Fact]
    public async Task SaveOwnAsync_UpdatesApartmentPreferencesForResidents()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await SeedLanguageAsync(factory, "ar");
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = ApartmentId });
            await db.SaveChangesAsync();
        }
        var service = CreateService(factory);

        await service.SaveOwnAsync(accountId.ToString(), new OwnSettings
        {
            Language = "ar",
            UiTheme = "dark",
            PreferredPaymentMethod = "CASH",
            NotificationPreferences = new NotificationPreferences { WhatsApp = false, Email = true, InApp = false }
        }, accountId.ToString(), "resident", BuildingId, ApartmentId);

        await using var verify = await factory.CreateDbContextAsync();
        var apartment = await verify.Apartments.SingleAsync();
        Assert.Equal("ar", apartment.Language);
        Assert.False(apartment.NotifyWhatsApp);
        Assert.True(apartment.NotifyEmail);
        Assert.False(apartment.NotifyInApp);
        Assert.Equal("cash", apartment.PreferredPaymentMethod);
        var preference = await verify.UserPreferences.SingleAsync();
        Assert.Contains("\"UiTheme\":\"dark\"", preference.PreferenceJson);
    }

    [Fact]
    public async Task SaveOwnAsync_ReusesThePreferenceRow()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await SeedLanguageAsync(factory, "ar");
        var service = CreateService(factory);

        await service.SaveOwnAsync(accountId.ToString(), new OwnSettings { Language = "ar" },
            accountId.ToString(), "admin");
        await service.SaveOwnAsync(accountId.ToString(), new OwnSettings
        {
            Language = "ar", PreferredPaymentMethod = "bank"
        }, accountId.ToString(), "admin");

        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.UserPreferences.ToListAsync());
        Assert.Contains("\"PreferredPaymentMethod\":\"bank\"",
            (await db.UserPreferences.SingleAsync()).PreferenceJson);
    }

    [Theory]
    [InlineData("zz-ZZ", "instapay")]
    [InlineData("ar", "gold")]
    public async Task SaveOwnAsync_RejectsUnsupportedLanguageOrPaymentMethod(string language, string payment)
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await SeedLanguageAsync(factory, "ar");
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveOwnAsync(
            accountId.ToString(), new OwnSettings { Language = language, PreferredPaymentMethod = payment },
            accountId.ToString(), "admin"));
    }

    [Fact]
    public async Task SaveOwnAsync_RejectsDisabledLanguageUnknownAccountAndMissingApartment()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await SeedLanguageAsync(factory, "en", isEnabled: false);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveOwnAsync(
            accountId.ToString(), new OwnSettings { Language = "en" }, accountId.ToString(), "admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveOwnAsync(
            Guid.NewGuid().ToString(), new OwnSettings { Language = "en" }, accountId.ToString(), "admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SaveOwnAsync(
            accountId.ToString(), new OwnSettings { Language = "en" }, accountId.ToString(), "resident"));
    }

    [Fact]
    public async Task SaveOwnAsync_RejectsUnknownApartmentForResidents()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await SeedLanguageAsync(factory, "ar");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(factory).SaveOwnAsync(
            accountId.ToString(), new OwnSettings { Language = "ar" },
            accountId.ToString(), "resident", BuildingId, "missing"));

        Assert.Equal("apartment-not-found", error.Message);
    }

    // ----------------------------------------------------------------
    // Own theme / profile reads
    // ----------------------------------------------------------------

    [Fact]
    public async Task GetOwnThemeAsync_NormalizesStoredTheme()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var service = CreateService(factory);

        Assert.Equal("green", await service.GetOwnThemeAsync("not-a-guid"));
        Assert.Equal("green", await service.GetOwnThemeAsync(accountId.ToString()));

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.UserPreferences.Add(new UserPreferenceEntity
            {
                PreferenceId = Guid.NewGuid(), AccountId = accountId,
                PreferenceKey = "profile.settings.v1",
                PreferenceJson = """{"UiTheme":"ocean"}""",
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        Assert.Equal("ocean", await service.GetOwnThemeAsync(accountId.ToString()));

        await using (var db = await factory.CreateDbContextAsync())
        {
            (await db.UserPreferences.SingleAsync()).PreferenceJson = """{"UiTheme":"unknown"}""";
            await db.SaveChangesAsync();
        }
        Assert.Equal("green", await service.GetOwnThemeAsync(accountId.ToString()));

        await using (var db = await factory.CreateDbContextAsync())
        {
            (await db.UserPreferences.SingleAsync()).PreferenceJson = "{not json";
            await db.SaveChangesAsync();
        }
        Assert.Equal("green", await service.GetOwnThemeAsync(accountId.ToString()));
    }

    [Fact]
    public async Task GetAccountProfileAsync_HandlesInvalidMissingAndExistingAccounts()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, displayName: "Resident", phone: "+201000000010");
        var service = CreateService(factory);

        Assert.Null(await service.GetAccountProfileAsync("not-a-guid"));
        Assert.Null(await service.GetAccountProfileAsync(Guid.NewGuid().ToString()));
        var profile = await service.GetAccountProfileAsync(accountId.ToString());
        Assert.NotNull(profile);
        Assert.Equal("Resident", profile!.Value.Name);
        Assert.Equal("+201000000010", profile.Value.Phone);
    }

    [Fact]
    public async Task GetOwnAsync_ReturnsEmptyForUnknownAccount()
    {
        var settings = await CreateService(CreateFactory()).GetOwnAsync("not-a-guid");

        Assert.Equal("", settings.DisplayName);
    }

    // ----------------------------------------------------------------
    // UpdateOwnIdentityProfileAsync
    // ----------------------------------------------------------------

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_RejectsInvalidArguments()
    {
        var service = CreateService(CreateFactory());
        var validId = Guid.NewGuid().ToString();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            "not-a-guid", "admin", null, null, new OwnSettings { DisplayName = "Ok" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null, new OwnSettings { DisplayName = "a" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null, new OwnSettings { DisplayName = new string('a', 161) }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null,
            new OwnSettings { DisplayName = "Ok", ApartmentLabel = new string('a', 61) }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null,
            new OwnSettings { DisplayName = "Ok", LegalName = new string('a', 201) }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null,
            new OwnSettings { DisplayName = "Ok", PrimaryEmail = "not-an-email" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null,
            new OwnSettings { DisplayName = "Ok", PhotoUrl = "ftp://example.test/photo.png" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null,
            new OwnSettings { DisplayName = "Ok", PhotoUrl = "relative/photo.png" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null, new OwnSettings { DisplayName = "Ok" }, "12ab", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null, new OwnSettings { DisplayName = "Ok" }, "123", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "admin", null, null, new OwnSettings { DisplayName = "Ok" }, new string('1', 13), null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            validId, "superadmin", null, null, new OwnSettings { DisplayName = "Ok" }, "1234", null));
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_ResidentRequiresApartmentOccupancy()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", null, null,
            new OwnSettings { DisplayName = "Resident" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, "missing",
            new OwnSettings { DisplayName = "Resident" }, null, null));

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = ApartmentId });
            await db.SaveChangesAsync();
        }
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, ApartmentId,
            new OwnSettings { DisplayName = "Resident" }, null, null));
        Assert.Equal("apartment-access-denied", error.Message);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_ResidentUpdatesApartmentAndProfile()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var personId = await GetPersonIdAsync(factory, accountId);
        await SeedApartmentWithOccupancyAsync(factory, personId);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        var service = CreateService(factory, hasher: hasher);

        await service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, ApartmentId,
            new OwnSettings
            {
                DisplayName = " New Owner ",
                ApartmentLabel = " A-12 ",
                PrimaryPhone = "+201000000002"
            }, null, "111111");

        await using var db = await factory.CreateDbContextAsync();
        var person = await db.Persons.SingleAsync();
        Assert.Equal("New Owner", person.DisplayName);
        Assert.Equal("+201000000002", person.PrimaryPhone);
        var apartment = await db.Apartments.SingleAsync();
        Assert.Equal("New Owner", apartment.Owner);
        Assert.Equal("A-12", apartment.Label);
        Assert.Equal("+201000000002", apartment.Phone);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_AdminRequiresScopedRole()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "admin", null, null, new OwnSettings { DisplayName = "Admin" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "admin", BuildingId, null,
            new OwnSettings { DisplayName = "Admin" }, null, null));

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = BuildingId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }

        await service.UpdateOwnIdentityProfileAsync(accountId.ToString(), "admin", BuildingId, null,
            new OwnSettings { DisplayName = "Updated Admin", PrimaryEmail = "person@example.test" }, null, null);

        await using var verify = await factory.CreateDbContextAsync();
        Assert.Equal("Updated Admin", (await verify.Persons.SingleAsync()).DisplayName);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_SuperAdminRequiresRoleAndFreshMfa()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, email: "admin@example.test");
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "superadmin", null, null,
            new OwnSettings { DisplayName = "Super" }, null, null));

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
                ScopeType = 0, ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "superadmin", null, null,
            new OwnSettings { DisplayName = "Super", PrimaryEmail = "new@example.test" }, null, null));
        Assert.Equal("fresh-mfa-required-for-contact-change", error.Message);

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
            {
                AccountId = accountId, IsEnabled = true,
                LastVerifiedAtUtc = DateTime.UtcNow.AddMinutes(-30)
            });
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "superadmin", null, null,
            new OwnSettings { DisplayName = "Super", PrimaryEmail = "new@example.test" }, null, null));

        await using (var db = await factory.CreateDbContextAsync())
        {
            (await db.UserTwoFactorSettings.SingleAsync()).LastVerifiedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        await service.UpdateOwnIdentityProfileAsync(accountId.ToString(), "superadmin", null, null,
            new OwnSettings { DisplayName = "Super Admin", PrimaryEmail = "new@example.test" }, null, null);

        await using var verify = await factory.CreateDbContextAsync();
        Assert.Equal("new@example.test", (await verify.Persons.SingleAsync()).PrimaryEmail);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_RejectsUnsupportedRole()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(factory)
            .UpdateOwnIdentityProfileAsync(accountId.ToString(), "guest", null, null,
                new OwnSettings { DisplayName = "Guest" }, null, null));

        Assert.Equal("unsupported-account-role", error.Message);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_RejectsDuplicateEmailAndPhone()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Other",
                PrimaryEmail = "other@example.test", PrimaryPhone = "+201000000099",
                CreatedAtUtc = DateTime.UtcNow
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = BuildingId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService(factory);

        var emailError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateOwnIdentityProfileAsync(accountId.ToString(), "admin", BuildingId, null,
                new OwnSettings { DisplayName = "Mine", PrimaryEmail = "other@example.test" }, null, null));
        Assert.Equal("email-already-in-use", emailError.Message);

        var phoneError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateOwnIdentityProfileAsync(accountId.ToString(), "admin", BuildingId, null,
                new OwnSettings { DisplayName = "Mine", PrimaryPhone = "+201000000099" }, null, null));
        Assert.Equal("phone-already-in-use", phoneError.Message);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_RequiresCurrentPinForResidentContactChange()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var personId = await GetPersonIdAsync(factory, accountId);
        await SeedApartmentWithOccupancyAsync(factory, personId);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        var service = CreateService(factory, hasher: hasher);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, ApartmentId,
            new OwnSettings { DisplayName = "Owner", PrimaryPhone = "+201000000002" }, null, null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, ApartmentId,
            new OwnSettings { DisplayName = "Owner", PrimaryPhone = "+201000000002" }, null, "999999"));

        await service.UpdateOwnIdentityProfileAsync(
            accountId.ToString(), "resident", BuildingId, ApartmentId,
            new OwnSettings { DisplayName = "Owner", PrimaryPhone = "+201000000002" }, null, "111111");

        await using var verify = await factory.CreateDbContextAsync();
        Assert.Equal("+201000000002", (await verify.Persons.SingleAsync()).PrimaryPhone);
    }

    [Fact]
    public async Task UpdateOwnIdentityProfileAsync_ChangesPinAndRevokesOldCredential()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        await using (var seedDb = await factory.CreateDbContextAsync())
        {
            seedDb.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = BuildingId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await seedDb.SaveChangesAsync();
        }
        var service = CreateService(factory, hasher: hasher);

        await service.UpdateOwnIdentityProfileAsync(accountId.ToString(), "admin", BuildingId, null,
            new OwnSettings { DisplayName = "Admin", PrimaryEmail = "person@example.test" },
            "222222", "111111");

        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.UserCredentials.Where(item => item.RevokedAtUtc != null).ToListAsync());
        var active = await db.UserCredentials.SingleAsync(item => item.RevokedAtUtc == null);
        Assert.True(hasher.VerifyPin("222222", active.CredentialHash));
        Assert.False((await db.UserAccounts.SingleAsync()).MustChangePin);
    }

    // ----------------------------------------------------------------
    // UpdateResidentProfileAsync
    // ----------------------------------------------------------------

    [Fact]
    public async Task UpdateResidentProfileAsync_UpdatesProfileCredentialsAndAuditEvent()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var personId = await GetPersonIdAsync(factory, accountId);
        await SeedApartmentWithOccupancyAsync(factory, personId);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        var service = CreateService(factory, hasher: hasher);
        string securityStamp;
        await using (var db = await factory.CreateDbContextAsync())
        {
            securityStamp = (await db.UserAccounts.SingleAsync()).SecurityStamp;
        }

        await service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, " Owner Name ", " A-1 ", "+201000000002",
            "222222", "111111", accountId.ToString(), "resident");

        await using var verify = await factory.CreateDbContextAsync();
        var person = await verify.Persons.SingleAsync();
        Assert.Equal("Owner Name", person.DisplayName);
        Assert.Equal("+201000000002", person.PrimaryPhone);
        var apartment = await verify.Apartments.SingleAsync();
        Assert.Equal("Owner Name", apartment.Owner);
        Assert.Equal("A-1", apartment.Label);
        Assert.Equal("+201000000002", apartment.Phone);
        var account = await verify.UserAccounts.SingleAsync();
        Assert.NotEqual(securityStamp, account.SecurityStamp);
        Assert.False(account.MustChangePin);
        var active = await verify.UserCredentials.SingleAsync(item => item.RevokedAtUtc == null);
        Assert.True(hasher.VerifyPin("222222", active.CredentialHash));
        var auditEvent = await verify.AuditEvents.SingleAsync();
        Assert.Equal("resident.profile_update", auditEvent.EventType);
    }

    [Fact]
    public async Task UpdateResidentProfileAsync_RejectsInvalidPinFormat()
    {
        var service = CreateService(CreateFactory());

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "+201000000001", "12ab", "111111",
            Guid.NewGuid().ToString(), "resident"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "+201000000001", "12345", "111111",
            Guid.NewGuid().ToString(), "resident"));
    }

    [Fact]
    public async Task UpdateResidentProfileAsync_RejectsUnknownApartmentAccountAndMissingOccupancy()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, "missing", "Owner", "A-1", "", null, "", accountId.ToString(), "resident"));

        await SeedApartmentWithOccupancyAsync(factory, Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "", null, "", Guid.NewGuid().ToString(), "resident"));

        var personId = await GetPersonIdAsync(factory, accountId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "", null, "", accountId.ToString(), "resident"));
        _ = personId;
    }

    [Fact]
    public async Task UpdateResidentProfileAsync_RejectsWrongCurrentPinAndDuplicatePhone()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var personId = await GetPersonIdAsync(factory, accountId);
        await SeedApartmentWithOccupancyAsync(factory, personId);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Other",
                PrimaryPhone = "+201000000077", CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService(factory, hasher: hasher);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "", "222222", "999999", accountId.ToString(), "resident"));

        var duplicate = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateResidentProfileAsync(
            BuildingId, ApartmentId, "Owner", "A-1", "+201000000077", null, "", accountId.ToString(), "resident"));
        Assert.Equal("phone-already-in-use", duplicate.Message);
    }

    // ----------------------------------------------------------------
    // UpdateAdminProfileAsync
    // ----------------------------------------------------------------

    [Fact]
    public async Task UpdateAdminProfileAsync_UpdatesFieldsAndRotatesPin()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, displayName: "Old", phone: "+201000000001");
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        var service = CreateService(factory, hasher: hasher);

        await service.UpdateAdminProfileAsync(accountId.ToString(), " New Name ",
            "+201000000002", "+201000000003", "222222", "111111", "admin");

        await using var db = await factory.CreateDbContextAsync();
        var person = await db.Persons.SingleAsync();
        Assert.Equal("New Name", person.DisplayName);
        Assert.Equal("+201000000002", person.PrimaryPhone);
        Assert.Equal("+201000000003", person.Whatsapp);
        var active = await db.UserCredentials.SingleAsync(item => item.RevokedAtUtc == null);
        Assert.True(hasher.VerifyPin("222222", active.CredentialHash));
    }

    [Fact]
    public async Task UpdateAdminProfileAsync_RejectsInvalidInputs()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        var service = CreateService(factory, hasher: hasher);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAdminProfileAsync(
            "not-a-guid", "Name", "", "", null, "", "admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAdminProfileAsync(
            accountId.ToString(), "Name", "", "", "abc", "", "admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAdminProfileAsync(
            Guid.NewGuid().ToString(), "Name", "", "", null, "", "admin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAdminProfileAsync(
            accountId.ToString(), "Name", "+201000000002", "", null, "999999", "admin"));
    }

    [Fact]
    public async Task UpdateAdminProfileAsync_RejectsDuplicatePhone()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, phone: "+201000000001");
        var hasher = new BcryptPasswordHasher();
        await SeedCredentialAsync(factory, accountId, hasher, "111111");
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Other",
                PrimaryPhone = "+201000000088", CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(factory, hasher: hasher)
            .UpdateAdminProfileAsync(accountId.ToString(), "Name", "+201000000088", "", null, "111111", "admin"));
        Assert.Equal("phone-already-in-use", error.Message);
    }

    // ----------------------------------------------------------------
    // UpdateSuperAdminNameAsync
    // ----------------------------------------------------------------

    [Fact]
    public async Task UpdateSuperAdminNameAsync_UpdatesNameAndStamp()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory, displayName: "Old");
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
                ScopeType = 0, ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService(factory);

        await service.UpdateSuperAdminNameAsync(accountId.ToString(), " New Super ");

        await using var verify = await factory.CreateDbContextAsync();
        Assert.Equal("New Super", (await verify.Persons.SingleAsync()).DisplayName);
    }

    [Fact]
    public async Task UpdateSuperAdminNameAsync_HandlesInvalidAndUnauthorizedAccounts()
    {
        var factory = CreateFactory();
        var accountId = await SeedAccountAsync(factory);
        var service = CreateService(factory);

        await service.UpdateSuperAdminNameAsync(accountId.ToString(), "  ");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateSuperAdminNameAsync("not-a-guid", "Name"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateSuperAdminNameAsync(Guid.NewGuid().ToString(), "Name"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.UpdateSuperAdminNameAsync(accountId.ToString(), "Name"));
    }

    // ----------------------------------------------------------------
    // Helpers
    // ----------------------------------------------------------------

    private static Mock<IAuditLogger> CreateAudit()
    {
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        return audit;
    }

    private static SettingsService CreateService(
        IDbContextFactory<AppDbContext> factory,
        IAuditLogger? audit = null,
        IPasswordHasher? hasher = null) =>
        new(factory,
            audit ?? CreateAudit().Object,
            buildings: null!,
            encryption: new AesEncryptionService(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Encryption:SecretKey"] = "settings-tests-secret-key" })
                .Build()),
            hasher: hasher ?? new BcryptPasswordHasher(),
            logger: NullLogger<SettingsService>.Instance);

    private static IDbContextFactory<AppDbContext> CreateFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new TestDbContextFactory(options);
    }

    private static async Task<Guid> SeedAccountAsync(
        IDbContextFactory<AppDbContext> factory,
        string displayName = "Person",
        string? email = "person@example.test",
        string phone = "+201000000001")
    {
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        await using var db = await factory.CreateDbContextAsync();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = displayName, PrimaryEmail = email,
            PrimaryPhone = phone, CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return accountId;
    }

    private static async Task<Guid> GetPersonIdAsync(IDbContextFactory<AppDbContext> factory, Guid accountId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return (await db.UserAccounts.SingleAsync(item => item.AccountId == accountId)).PersonId;
    }

    private static async Task SeedLanguageAsync(
        IDbContextFactory<AppDbContext> factory, string culture, bool isEnabled = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Languages.Add(new LanguageEntity
        {
            CultureCode = culture, EnglishName = culture, NativeName = culture,
            Direction = "LTR", IsEnabled = isEnabled, IsDefault = true
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedApartmentWithOccupancyAsync(
        IDbContextFactory<AppDbContext> factory, Guid personId)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = ApartmentId });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = ApartmentId,
            PersonId = personId, ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            RecordedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedCredentialAsync(
        IDbContextFactory<AppDbContext> factory, Guid accountId, IPasswordHasher hasher, string pin)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = 0,
            CredentialHash = hasher.HashPin(pin), HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
