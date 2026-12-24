using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the read-side backup endpoints registered by MobileApiRegistration.Backups1:
/// the platform inventory, protected backup downloads (including the integrity failure)
/// and backup deletion.
/// </summary>
[Collection("Backup file protector")]
public sealed class MobileBackupsReadCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    private static HttpClient SuperAdmin(MobileCoverageS06Host host, MobileCoverageS06Actors actors,
        bool freshMfa = true, bool impersonated = false) =>
        host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: freshMfa, impersonated: impersonated);

    private static string BackupsFolder(MobileCoverageS06Host host) =>
        ScheduledBackupService.GetBackupsFolder(
            host.Services.GetRequiredService<IWebHostEnvironment>());

    [Fact]
    public async Task Backup_inventory_requires_a_superadmin_with_fresh_mfa()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.GetAsync("/api/v1/mobile/platform/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
                tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp)
                .GetAsync("/api/v1/mobile/platform/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SuperAdmin(host, actors, freshMfa: false)
                .GetAsync("/api/v1/mobile/platform/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SuperAdmin(host, actors, impersonated: true)
                .GetAsync("/api/v1/mobile/platform/backups")).StatusCode);
    }

    [Fact]
    public async Task Backup_inventory_returns_collections_stats_and_schedule()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        var response = await SuperAdmin(host, actors)
            .GetFromJsonAsync<JsonElement>("/api/v1/mobile/platform/backups");

        Assert.True(response.GetProperty("collections").GetArrayLength() > 0);
        Assert.True(response.GetProperty("stats").GetArrayLength() > 0);
        Assert.Equal(0, response.GetProperty("files").GetArrayLength());
        Assert.Equal("default", response.GetProperty("schedule").GetProperty("id").GetString());
    }

    [Fact]
    public async Task Download_serves_a_protected_backup_and_reports_corruption()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        BackupFileProtector.Initialize("s06-download-secret");
        var folder = BackupsFolder(host);
        var payload = new byte[] { 1, 2, 3, 4 };
        await File.WriteAllBytesAsync(Path.Combine(folder, "good-s06.zip"),
            BackupFileProtector.Protect(payload));
        var corrupt = BackupFileProtector.Protect(payload);
        corrupt[^1] ^= 0xFF;
        await File.WriteAllBytesAsync(Path.Combine(folder, "corrupt-s06.zip"), corrupt);
        var client = SuperAdmin(host, actors);

        var noFreshMfa = await SuperAdmin(host, actors, freshMfa: false)
            .GetAsync("/api/v1/mobile/platform/backups/good-s06.zip/download");
        Assert.Equal(HttpStatusCode.Forbidden, noFreshMfa.StatusCode);

        var download = await client.GetAsync("/api/v1/mobile/platform/backups/good-s06.zip/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/zip", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal(payload, await download.Content.ReadAsByteArrayAsync());

        var corrupted = await client.GetAsync("/api/v1/mobile/platform/backups/corrupt-s06.zip/download");
        Assert.Equal(HttpStatusCode.InternalServerError, corrupted.StatusCode);

        var missing = await client.GetAsync("/api/v1/mobile/platform/backups/missing-s06.zip/download");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Delete_requires_superadmin_and_removes_the_file()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var folder = BackupsFolder(host);
        var fileName = "delete-s06.zip";
        await File.WriteAllBytesAsync(Path.Combine(folder, fileName), new byte[] { 1 });

        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
                tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp)
                .DeleteAsync("/api/v1/mobile/platform/backups/" + fileName)).StatusCode);

        var deleted = await SuperAdmin(host, actors)
            .DeleteAsync("/api/v1/mobile/platform/backups/" + fileName);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.False(File.Exists(Path.Combine(folder, fileName)));
    }
}
