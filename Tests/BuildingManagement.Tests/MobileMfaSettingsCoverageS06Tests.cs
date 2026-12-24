using System.Net;
using System.Net.Http.Json;
using System.Text;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the MFA endpoints registered by MobileApiRegistration.Settings1: setup for
/// eligible administrators, enable/disable validation and TOTP verification for the
/// SuperAdmin.
/// </summary>
public sealed class MobileMfaSettingsCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    private static HttpClient Admin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
            tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp);

    private static HttpClient SuperAdmin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);

    [Fact]
    public async Task Mfa_setup_is_limited_to_eligible_administrators()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
                actors.ApartmentId, actors.TenantId, MobileCoverageS06Actors.Stamp)
                .PostAsync("/api/v1/mobile/settings/mfa/setup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SuperAdmin(host, actors).PostAsync("/api/v1/mobile/settings/mfa/setup", null)).StatusCode);

        var setup = await Admin(host, actors).PostAsync("/api/v1/mobile/settings/mfa/setup", null);
        var body = await setup.Content.ReadAsStringAsync();
        Assert.True(setup.StatusCode == HttpStatusCode.OK, body);
        using var document = System.Text.Json.JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("setupToken").GetString()));
        Assert.StartsWith("otpauth://totp/", document.RootElement.GetProperty("provisioningUri").GetString());
    }

    [Fact]
    public async Task Mfa_setup_conflicts_when_mfa_is_already_enabled()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        await using (var db = host.CreateDbContext())
        {
            db.UserTwoFactorSettings.Add(new BuildingManagementMvc.Data.Entities.UserTwoFactorSettingEntity
            {
                AccountId = actors.AdminId, IsEnabled = true, EnrolledAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var response = await Admin(host, actors).PostAsync("/api/v1/mobile/settings/mfa/setup", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Mfa_enable_requires_a_cached_setup_token_and_valid_code()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var admin = Admin(host, actors);

        var unknownToken = await admin.PostAsJsonAsync("/api/v1/mobile/settings/mfa/enable",
            new { setupToken = "never-issued", code = "123456" });
        Assert.Equal(HttpStatusCode.BadRequest, unknownToken.StatusCode);

        var setup = await admin.PostAsync("/api/v1/mobile/settings/mfa/setup", null);
        using var document = System.Text.Json.JsonDocument.Parse(await setup.Content.ReadAsStringAsync());
        var setupToken = document.RootElement.GetProperty("setupToken").GetString();

        var badCode = await admin.PostAsJsonAsync("/api/v1/mobile/settings/mfa/enable",
            new { setupToken, code = "000000" });
        Assert.Equal(HttpStatusCode.BadRequest, badCode.StatusCode);
    }

    [Fact]
    public async Task Mfa_disable_rejects_non_admins_and_invalid_codes()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
                actors.ApartmentId, actors.TenantId, MobileCoverageS06Actors.Stamp)
                .PostAsJsonAsync("/api/v1/mobile/settings/mfa/disable", new { code = "123456" })).StatusCode);

        var noSetting = await Admin(host, actors)
            .PostAsJsonAsync("/api/v1/mobile/settings/mfa/disable", new { code = "123456" });
        Assert.Equal(HttpStatusCode.BadRequest, noSetting.StatusCode);
    }

    [Fact]
    public async Task Mfa_verify_requires_superadmin_and_accepts_a_valid_totp()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        const string secret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";
        var encryption = host.Services.GetRequiredService<IEncryptionService>();
        await using (var db = host.CreateDbContext())
        {
            var setting = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
                .SingleAsync(db.UserTwoFactorSettings, item => item.AccountId == actors.SuperAdminId);
            setting.SecretCiphertext = Encoding.UTF8.GetBytes(encryption.Encrypt(secret));
            setting.KeyVersion = "aes-gcm-v1";
            setting.LastAcceptedTimeStep = null;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Admin(host, actors)
                .PostAsJsonAsync("/api/v1/mobile/settings/mfa/verify", new { code = "123456" })).StatusCode);

        var invalid = await SuperAdmin(host, actors)
            .PostAsJsonAsync("/api/v1/mobile/settings/mfa/verify", new { code = "000000" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var code = TotpAuthenticator.GenerateCode(secret, DateTimeOffset.UtcNow);
        var verified = await SuperAdmin(host, actors)
            .PostAsJsonAsync("/api/v1/mobile/settings/mfa/verify", new { code });
        var body = await verified.Content.ReadAsStringAsync();
        Assert.True(verified.StatusCode == HttpStatusCode.NoContent, body);
    }
}
