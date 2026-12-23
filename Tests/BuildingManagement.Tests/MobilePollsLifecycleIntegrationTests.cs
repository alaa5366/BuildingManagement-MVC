using BuildingManagement.SqlServerIntegration;
using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// End-to-end poll lifecycle through the mobile API: an admin creates a poll, the
/// resident votes exactly once, and a poll that received votes is retained as history
/// while an untouched poll can be deleted.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobilePollsLifecycleIntegrationTests
{
    private const string DeviceId = "integration-device-polls";

    private static async Task<(HttpClient Client, string AccessToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (client, accessToken!);
    }

    private static async Task<(string PollId, string OptionId)> CreatePollAsync(HttpClient admin)
    {
        var created = await admin.PostAsJsonAsync("/api/v1/mobile/polls", new
        {
            question = "IT poll " + Guid.NewGuid().ToString("N")[..8],
            description = "integration fixture",
            options = new[] { "Option A", "Option B" },
            deadline = (string?)null
        });
        var body = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        return (document.RootElement.GetProperty("id").GetString()!,
            document.RootElement.GetProperty("options")[0].GetProperty("id").GetString()!);
    }

    /// <summary>
    /// Removes every poll fixture created by this test class (question prefix "IT poll ").
    /// A voted poll cannot be deleted through the API by design, so its rows (including
    /// ballots encrypted with an old Data Protection key) are removed directly. They are
    /// shared-database fixtures, never real data.
    /// </summary>
    private static async Task CleanPollFixturesAsync()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(IntegrationAppFactory.ConnectionString).Options);
        var pollIds = await db.PollDefinitions
            .Where(poll => poll.Question.StartsWith("IT poll "))
            .Select(poll => poll.Id)
            .ToListAsync();
        foreach (var pollId in pollIds)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollBallots WHERE PollId = {pollId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollEligibility WHERE PollId = {pollId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollVotingPolicies WHERE PollId = {pollId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollLifecycleEvents WHERE PollId = {pollId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollChoiceOptions WHERE PollId = {pollId}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM PollDefinitions WHERE Id = {pollId}");
        }
    }

    [SqlServerFact]
    public async Task A_voted_poll_is_retained_while_an_untouched_poll_can_be_deleted()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await CleanPollFixturesAsync();
        try
        {
            await RunPollLifecycleAsync();
        }
        finally
        {
            await CleanPollFixturesAsync();
        }
    }

    private static async Task RunPollLifecycleAsync()
    {
        await using var factory = new IntegrationAppFactory();
        var (admin, _) = await SignInAsync(factory, "01000000088");
        var (resident, _) = await SignInAsync(factory, "01000000099");

        var (pollId, optionId) = await CreatePollAsync(admin);
        var list = await resident.GetStringAsync("/api/v1/mobile/polls");
        Assert.Contains(pollId, list);

        var vote = await resident.PostAsJsonAsync($"/api/v1/mobile/polls/{pollId}/vote", new { optionId });
        Assert.Equal(HttpStatusCode.OK, vote.StatusCode);

        // One vote per apartment.
        var secondVote = await resident.PostAsJsonAsync($"/api/v1/mobile/polls/{pollId}/vote", new { optionId });
        Assert.Equal(HttpStatusCode.Conflict, secondVote.StatusCode);

        // A poll that received a vote is retained history and cannot be deleted.
        var refusedDelete = await admin.DeleteAsync($"/api/v1/mobile/polls/{pollId}");
        Assert.Equal(HttpStatusCode.Conflict, refusedDelete.StatusCode);

        // An untouched poll can be deleted, which keeps the fixture surface clean.
        var (cleanupId, _) = await CreatePollAsync(admin);
        var delete = await admin.DeleteAsync($"/api/v1/mobile/polls/{cleanupId}");
        Assert.Equal(HttpStatusCode.OK, delete.StatusCode);
        var afterDelete = await resident.GetStringAsync("/api/v1/mobile/polls");
        Assert.DoesNotContain(cleanupId, afterDelete);
    }

    [SqlServerFact]
    public async Task Unknown_poll_status_and_delete_are_guarded()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (admin, _) = await SignInAsync(factory, "01000000088");
        var unknown = Guid.NewGuid().ToString("N");

        var status = await admin.PatchAsJsonAsync($"/api/v1/mobile/polls/{unknown}/status", new { closed = true });
        var delete = await admin.DeleteAsync($"/api/v1/mobile/polls/{unknown}");

        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [SqlServerFact]
    public async Task Creating_a_poll_with_too_few_options_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (admin, _) = await SignInAsync(factory, "01000000088");

        var response = await admin.PostAsJsonAsync("/api/v1/mobile/polls", new
        {
            question = "Only one option",
            description = (string?)null,
            options = new[] { "Only" },
            deadline = (string?)null
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
