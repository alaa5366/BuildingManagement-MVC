using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>Builds isolated settings services, identities and controllers for S24 coverage tests.</summary>
internal sealed class SettingsSupportCoverageS24
{
    public SettingsSupportCoverageS24()
    {
        Factory = new TestDbContextFactoryCoverageS24(TestOptionsCoverageS24.Create());
        Buildings = new BuildingsService(
            new BuildingSqlStore(Factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        var encryption = new AesEncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
            }).Build());
        Settings = new SettingsService(Factory, audit.Object, Buildings, encryption,
            new BcryptPasswordHasher(), NullLogger<SettingsService>.Instance);
        TwoFactor = new TwoFactorService(Factory, encryption, NullLogger<TwoFactorService>.Instance);
    }

    public TestDbContextFactoryCoverageS24 Factory { get; }
    public SettingsService Settings { get; }
    public BuildingsService Buildings { get; }
    public TwoFactorService TwoFactor { get; }

    public async Task<Guid> SeedAccountAsync(string displayName = "Settings User", string? phone = null)
    {
        var accountId = Guid.NewGuid();
        await using var db = Factory.CreateDbContext();
        var personId = Guid.NewGuid();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = displayName,
            PrimaryPhone = phone,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId,
            PersonId = personId,
            AccountStatus = 1,
            SecurityStamp = "settings",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return accountId;
    }

    public async Task SeedLanguageAsync(string cultureCode, bool isEnabled = true)
    {
        await using var db = Factory.CreateDbContext();
        db.Languages.Add(new LanguageEntity
        {
            CultureCode = cultureCode,
            EnglishName = cultureCode,
            NativeName = cultureCode,
            Direction = "LTR",
            IsEnabled = isEnabled,
            SortOrder = 0
        });
        await db.SaveChangesAsync();
    }

    public async Task SeedRoleAsync(Guid accountId, string roleKey, byte scopeType = 0, string? buildingId = null)
    {
        await using var db = Factory.CreateDbContext();
        if (!await db.RoleDefinitions.AnyAsync(item => item.RoleKey == roleKey))
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = roleKey,
                DisplayName = roleKey,
                IsSystemRole = true,
                IsActive = true
            });
        }
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = roleKey,
            ScopeType = scopeType,
            ScopeBuildingId = buildingId,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    public SettingsController CreateController(
        string role, Guid accountId, string? buildingId = null,
        string? apartmentId = null, bool impersonated = false)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Role, role),
            new(ClaimTypes.NameIdentifier, accountId.ToString("D"))
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartmentId", apartmentId));
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new SettingsController(Settings, Buildings, TwoFactor,
            NullLogger<SettingsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }
}
