using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile polls endpoints registered by MobileApiRegistration.Polls1 against an
/// EF InMemory database: role/feature/apartment guards, poll creation, voting, status and
/// deletion, including the validation branches.
/// </summary>
public sealed class MobilePollsCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    private static HttpClient Resident(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
            actors.ApartmentId, actors.TenantId, MobileCoverageS06Actors.Stamp);

    private static HttpClient Admin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
            tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp);

    [Fact]
    public async Task Poll_list_requires_a_building_and_a_known_role()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.GetAsync("/api/v1/mobile/polls")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.ResidentId.ToString("D"), "resident")
                .GetAsync("/api/v1/mobile/polls")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin", actors.BuildingId,
                tenantId: actors.TenantId).GetAsync("/api/v1/mobile/polls")).StatusCode);
    }

    [Fact]
    public async Task Poll_list_forbids_an_inactive_apartment_for_residents()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
            "apt-not-active", actors.TenantId, MobileCoverageS06Actors.Stamp);

        var response = await client.GetAsync("/api/v1/mobile/polls");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Poll_list_forbids_when_the_tenant_has_no_polls_feature()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        await using (var db = host.CreateDbContext())
        {
            foreach (var feature in db.PlanFeatures) feature.IsEnabled = false;
            await db.SaveChangesAsync();
        }

        var response = await Resident(host, actors).GetAsync("/api/v1/mobile/polls");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Admin_creates_a_poll_and_the_resident_votes_once()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var admin = Admin(host, actors);
        var resident = Resident(host, actors);

        var created = await admin.PostAsJsonAsync("/api/v1/mobile/polls", new
        {
            question = "Which color?",
            description = "coverage poll",
            options = new[] { "Red", "Blue" },
            deadline = "2099-12-31"
        });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var createdDocument = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var pollId = createdDocument.RootElement.GetProperty("id").GetString();
        var optionId = createdDocument.RootElement.GetProperty("options")[0].GetProperty("id").GetString();

        var list = await resident.GetFromJsonAsync<JsonElement>("/api/v1/mobile/polls");
        Assert.Equal(1, list.GetProperty("totalCount").GetInt32());

        var vote = await resident.PostAsJsonAsync($"/api/v1/mobile/polls/{pollId}/vote", new { optionId });
        Assert.Equal(HttpStatusCode.OK, vote.StatusCode);

        var secondVote = await resident.PostAsJsonAsync($"/api/v1/mobile/polls/{pollId}/vote", new { optionId });
        Assert.Equal(HttpStatusCode.Conflict, secondVote.StatusCode);

        var deleteVoted = await admin.DeleteAsync($"/api/v1/mobile/polls/{pollId}");
        Assert.Equal(HttpStatusCode.Conflict, deleteVoted.StatusCode);
    }

    [Fact]
    public async Task Poll_creation_rejects_invalid_payloads()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var admin = Admin(host, actors);

        var tooFewOptions = await admin.PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Q", options = new[] { "only" } });
        Assert.Equal(HttpStatusCode.BadRequest, tooFewOptions.StatusCode);

        var duplicateOptions = await admin.PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Q", options = new[] { "same", "same" } });
        Assert.Equal(HttpStatusCode.BadRequest, duplicateOptions.StatusCode);

        var badDeadline = await admin.PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Q", options = new[] { "A", "B" }, deadline = "01/01/2030" });
        Assert.Equal(HttpStatusCode.BadRequest, badDeadline.StatusCode);
    }

    [Fact]
    public async Task Vote_validates_role_option_and_apartment()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var resident = Resident(host, actors);

        var asAdmin = await Admin(host, actors).PostAsJsonAsync("/api/v1/mobile/polls/poll-x/vote",
            new { optionId = "opt-x" });
        Assert.Equal(HttpStatusCode.Forbidden, asAdmin.StatusCode);

        var emptyOption = await resident.PostAsJsonAsync("/api/v1/mobile/polls/poll-x/vote",
            new { optionId = "" });
        Assert.Equal(HttpStatusCode.BadRequest, emptyOption.StatusCode);

        var longOption = await resident.PostAsJsonAsync("/api/v1/mobile/polls/poll-x/vote",
            new { optionId = new string('o', 65) });
        Assert.Equal(HttpStatusCode.BadRequest, longOption.StatusCode);

        var unknownPoll = await resident.PostAsJsonAsync("/api/v1/mobile/polls/poll-x/vote",
            new { optionId = "opt-x" });
        Assert.Equal(HttpStatusCode.Conflict, unknownPoll.StatusCode);
    }

    [Fact]
    public async Task Poll_status_and_delete_cover_success_and_not_found()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var admin = Admin(host, actors);

        var created = await admin.PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Toggle?", options = new[] { "A", "B" } });
        using var document = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        var pollId = document.RootElement.GetProperty("id").GetString();

        var close = await admin.PatchAsJsonAsync($"/api/v1/mobile/polls/{pollId}/status", new { closed = true });
        Assert.Equal(HttpStatusCode.OK, close.StatusCode);

        var statusMissing = await admin.PatchAsJsonAsync("/api/v1/mobile/polls/missing/status",
            new { closed = true });
        Assert.Equal(HttpStatusCode.NotFound, statusMissing.StatusCode);

        var statusInvalidId = await admin.PatchAsJsonAsync("/api/v1/mobile/polls/" + new string('x', 81) + "/status",
            new { closed = true });
        Assert.Equal(HttpStatusCode.BadRequest, statusInvalidId.StatusCode);

        var deleteMissing = await admin.DeleteAsync("/api/v1/mobile/polls/missing");
        Assert.Equal(HttpStatusCode.NotFound, deleteMissing.StatusCode);

        var deleteInvalidId = await admin.DeleteAsync("/api/v1/mobile/polls/" + new string('x', 81));
        Assert.Equal(HttpStatusCode.BadRequest, deleteInvalidId.StatusCode);

        var createdAgain = await admin.PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Delete me", options = new[] { "A", "B" } });
        using var againDocument = JsonDocument.Parse(await createdAgain.Content.ReadAsStringAsync());
        var deleteId = againDocument.RootElement.GetProperty("id").GetString();
        var deleted = await admin.DeleteAsync($"/api/v1/mobile/polls/{deleteId}");
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
    }

    [Fact]
    public async Task Poll_management_forbids_non_admins_and_tenants_without_the_feature()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        var resident = await Resident(host, actors).PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Q", options = new[] { "A", "B" } });
        Assert.Equal(HttpStatusCode.Forbidden, resident.StatusCode);

        var residentStatus = await Resident(host, actors)
            .PatchAsJsonAsync("/api/v1/mobile/polls/x/status", new { closed = true });
        Assert.Equal(HttpStatusCode.Forbidden, residentStatus.StatusCode);

        var residentDelete = await Resident(host, actors).DeleteAsync("/api/v1/mobile/polls/x");
        Assert.Equal(HttpStatusCode.Forbidden, residentDelete.StatusCode);

        await using (var db = host.CreateDbContext())
        {
            foreach (var feature in db.PlanFeatures) feature.IsEnabled = false;
            await db.SaveChangesAsync();
        }

        var adminCreate = await Admin(host, actors).PostAsJsonAsync("/api/v1/mobile/polls",
            new { question = "Q", options = new[] { "A", "B" } });
        Assert.Equal(HttpStatusCode.Forbidden, adminCreate.StatusCode);
    }
}
