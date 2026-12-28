using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile audit endpoint registered by MobileApiRegistration.Audit1:
/// authentication/authorization guards, page-size clamping, filter trimming and the
/// projection of audit documents into the mobile response contract.
/// </summary>
public sealed class MobileAuditCoverageS06Tests
{
    private const string DefaultQuery = "?page=1&pageSize=25";

    [Fact]
    public async Task Audit_endpoint_rejects_anonymous_callers()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/audit");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Audit_endpoint_forbids_non_superadmin_roles()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();
        var client = host.CreateClient(Guid.NewGuid().ToString("D"), "admin");

        var response = await client.GetAsync("/api/v1/mobile/superadmin/audit" + DefaultQuery);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, body);
    }

    [Fact]
    public async Task Audit_endpoint_forbids_an_impersonated_superadmin()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();
        var client = host.CreateClient(Guid.NewGuid().ToString("D"), "superadmin", impersonated: true);

        var response = await client.GetAsync("/api/v1/mobile/superadmin/audit" + DefaultQuery);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, body);
    }

    [Fact]
    public async Task Audit_endpoint_clamps_paging_and_maps_the_entries()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        var createdAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        host.Audit.Setup(logger => logger.QueryPageAsync(null, null, null, null, null,
                "login", null, 1, 50, null))
            .ReturnsAsync(new PagedResult<AuditEntryDoc>
            {
                Items =
                [
                    new AuditEntryDoc
                    {
                        Id = "entry-1", Action = "login", Severity = "info", BuildingId = "b1",
                        ApartmentId = "a1", UserId = "u1", UserRole = "admin", CreatedAt = createdAt,
                        Details = null
                    }
                ],
                CurrentPage = 1, PageSize = 50, TotalItems = 1
            });
        var client = host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);

        var response = await client.GetAsync(
            "/api/v1/mobile/superadmin/audit?action=%20login%20&severity=%20&page=0&pageSize=999");

        var payload = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, payload);
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("total").GetInt32());
        Assert.Equal(1, root.GetProperty("page").GetInt32());
        Assert.Equal(50, root.GetProperty("pageSize").GetInt32());
        var item = Assert.Single(root.GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal("entry-1", item.GetProperty("id").GetString());
        Assert.Equal("", item.GetProperty("details").GetString());
        Assert.Equal(createdAt, item.GetProperty("createdAt").GetDateTimeOffset().UtcDateTime);
    }

    [Fact]
    public async Task Audit_endpoint_returns_an_empty_page_with_defaults()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        var client = host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);

        var response = await client.GetFromJsonAsync<JsonElement>("/api/v1/mobile/superadmin/audit" + DefaultQuery);

        Assert.Equal(0, response.GetProperty("total").GetInt32());
        Assert.Equal(1, response.GetProperty("page").GetInt32());
        Assert.Equal(25, response.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Audit_csv_export_requires_superadmin_and_returns_formula_safe_csv()
    {
        await using var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);

        host.Audit.Setup(logger => logger.QueryAsync(null, null, null, null, null,
                "login", "warning", 50000, null))
            .ReturnsAsync(new List<AuditEntryDoc>
            {
                new()
                {
                    Id = "entry-export", Action = "login", Severity = "warning",
                    UserId = "=HYPERLINK(\"https://example.invalid\")",
                    UserRole = "admin", CreatedAt = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
                    Details = "private details"
                }
            });

        var client = host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);
        var response = await client.GetAsync("/api/v1/mobile/superadmin/audit/export.csv?action=login&severity=warning");

        var csv = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("text/csv", response.Content.Headers.ContentType?.ToString());
        Assert.Contains("login", csv);
        Assert.Contains("'=HYPERLINK", csv);
        Assert.DoesNotContain("private details", csv);
        Assert.True(response.Headers.CacheControl?.NoStore == true);
        Assert.True(response.Headers.CacheControl?.NoCache == true);
        Assert.True(response.Headers.CacheControl?.MustRevalidate == true);
    }

}
