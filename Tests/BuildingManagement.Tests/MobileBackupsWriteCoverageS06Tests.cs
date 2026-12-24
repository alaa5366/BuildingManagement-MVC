using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the write-side backup endpoints registered by MobileApiRegistration.Backups1:
/// backup creation validation, restore preview/execute validation, scheduled-backup
/// settings and the forced scheduler run.
/// </summary>
public sealed class MobileBackupsWriteCoverageS06Tests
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
        bool freshMfa = true, bool impersonated = false, bool omitAccountId = false) =>
        host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: freshMfa, impersonated: impersonated, omitAccountId: omitAccountId);

    private static byte[] SmallZip()
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("readme.txt").Open();
            entry.Write("not a backup"u8);
        }
        return output.ToArray();
    }

    [Fact]
    public async Task Backup_creation_validates_the_collection_selection()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var known = BackupService.GetKnownCollections().Keys.ToArray();

        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
                tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp)
                .PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                    new { collections = new[] { known[0] } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await SuperAdmin(host, actors, impersonated: true)
                .PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                    new { collections = new[] { known[0] } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                new { collections = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                new { collections = new[] { known[0], known[0] } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                new { collections = new[] { "NotACollection" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
                new { collections = known.Append("extra").ToArray() })).StatusCode);
    }

    [Fact]
    public async Task Restore_preview_validates_the_uploaded_archive()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var wrongExtension = await client.PostAsync(
            "/api/v1/mobile/platform/backups/restore/preview", FileForm("backup.txt", SmallZip()));
        Assert.Equal(HttpStatusCode.BadRequest, wrongExtension.StatusCode);

        var emptyFile = await client.PostAsync(
            "/api/v1/mobile/platform/backups/restore/preview", FileForm("backup.zip", []));
        Assert.Equal(HttpStatusCode.BadRequest, emptyFile.StatusCode);

        var invalidArchive = await client.PostAsync(
            "/api/v1/mobile/platform/backups/restore/preview", FileForm("backup.zip", SmallZip()));
        Assert.Equal(HttpStatusCode.BadRequest, invalidArchive.StatusCode);
    }

    [Fact]
    public async Task Restore_execute_validates_the_request_and_conflicts_on_an_unknown_session()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var known = BackupService.GetKnownCollections().Keys.First();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
                new { restoreSessionId = "", collections = new[] { known } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
                new { restoreSessionId = new string('s', 65), collections = new[] { known } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
                new { restoreSessionId = "session", collections = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
                new { restoreSessionId = "session", collections = new[] { known, known } })).StatusCode);

        var conflict = await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
            new { restoreSessionId = "session", collections = new[] { known }, overwrite = false });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task Backup_creation_returns_a_zip_for_a_valid_selection()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var known = BackupService.GetKnownCollections().Keys.First();

        var response = await SuperAdmin(host, actors).PostAsJsonAsync(
            "/api/v1/mobile/platform/backups/create", new { collections = new[] { known } });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.Equal("application/zip", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Schedule_settings_are_validated_and_saved()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var known = BackupService.GetKnownCollections().Keys.First();

        var impersonated = await SuperAdmin(host, actors, impersonated: true)
            .PutAsJsonAsync("/api/v1/mobile/platform/backups/schedule", new
            {
                id = "default", enabled = true, frequency = "daily", hour = 2,
                collections = new[] { known }, maxBackupsToKeep = 7
            });
        Assert.Equal(HttpStatusCode.Forbidden, impersonated.StatusCode);

        var invalid = await client.PutAsJsonAsync("/api/v1/mobile/platform/backups/schedule", new
        {
            id = "default", enabled = true, frequency = "daily", hour = 99,
            collections = new[] { known }, maxBackupsToKeep = 7
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var saved = await client.PutAsJsonAsync("/api/v1/mobile/platform/backups/schedule", new
        {
            id = "default", enabled = true, frequency = "weekly", hour = 3, dayOfWeek = 2,
            collections = new[] { known }, maxBackupsToKeep = 5
        });
        var body = await saved.Content.ReadAsStringAsync();
        Assert.True(saved.StatusCode == HttpStatusCode.OK, body);

        await using var db = host.CreateDbContext();
        var configuration = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .SingleAsync(db.BackupScheduleConfigurations);
        Assert.True(configuration.IsEnabled);
        Assert.Equal("weekly", configuration.Frequency);
    }

    [Fact]
    public async Task Restore_endpoints_forbid_a_caller_without_an_account_identifier()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors, omitAccountId: true);
        var known = BackupService.GetKnownCollections().Keys.First();

        var preview = await client.PostAsync("/api/v1/mobile/platform/backups/restore/preview",
            FileForm("backup.zip", SmallZip()));
        Assert.Equal(HttpStatusCode.Forbidden, preview.StatusCode);

        var execute = await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
            new { restoreSessionId = "session", collections = new[] { known } });
        Assert.Equal(HttpStatusCode.Forbidden, execute.StatusCode);
    }

    [Fact]
    public async Task Restore_preview_and_execute_round_trip_a_self_created_backup()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var known = BackupService.GetKnownCollections().Keys.First();

        var created = await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/create",
            new { collections = new[] { known } });
        var zip = await created.Content.ReadAsByteArrayAsync();
        Assert.NotEmpty(zip);

        var preview = await client.PostAsync("/api/v1/mobile/platform/backups/restore/preview",
            FileForm("backup.zip", zip));
        var previewBody = await preview.Content.ReadAsStringAsync();
        Assert.True(preview.StatusCode == HttpStatusCode.OK, previewBody);
        using var document = System.Text.Json.JsonDocument.Parse(previewBody);
        var sessionId = document.RootElement.GetProperty("restoreSessionId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(sessionId));

        var execute = await client.PostAsJsonAsync("/api/v1/mobile/platform/backups/restore/execute",
            new { restoreSessionId = sessionId, collections = new[] { known }, overwrite = true });
        var executeBody = await execute.Content.ReadAsStringAsync();
        Assert.True(execute.StatusCode == HttpStatusCode.OK, executeBody);
    }

    [Fact]
    public async Task Schedule_run_requires_permission_and_starts_a_forced_run()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
                tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp)
                .PostAsync("/api/v1/mobile/platform/backups/schedule/run", null)).StatusCode);

        var started = await SuperAdmin(host, actors)
            .PostAsync("/api/v1/mobile/platform/backups/schedule/run", null);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
    }

    private static MultipartFormDataContent FileForm(string fileName, byte[] bytes)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(file, "backupFile", fileName);
        return content;
    }
}
