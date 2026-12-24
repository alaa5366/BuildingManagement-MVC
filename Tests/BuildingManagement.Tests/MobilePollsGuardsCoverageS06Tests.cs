using System.Net;
using System.Net.Http.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the remaining poll guard branches in MobileApiRegistration.Polls1: voting from
/// an inactive apartment and poll management by an administrator without the
/// <c>polls.manage</c> grant.
/// </summary>
public sealed class MobilePollsGuardsCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    [Fact]
    public async Task Vote_forbids_an_inactive_apartment()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
            "apt-inactive", actors.TenantId, MobileCoverageS06Actors.Stamp);

        var response = await client.PostAsJsonAsync("/api/v1/mobile/polls/poll-x/vote",
            new { optionId = "opt-x" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Status_and_delete_forbid_an_admin_without_the_polls_permission()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        await using (var db = host.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(db.RolePermissions
                .Where(item => item.RoleKey == "admin" && item.PermissionKey == "polls.manage"));
            await db.SaveChangesAsync();
        }
        var admin = host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
            tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PatchAsJsonAsync("/api/v1/mobile/polls/x/status", new { closed = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.DeleteAsync("/api/v1/mobile/polls/x")).StatusCode);
    }
}
