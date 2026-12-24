using System.Net;
using System.Net.Http.Json;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the mobile permission-management endpoints in
/// MobileApiRegistration.Permissions1: the SuperAdmin guard, the permission catalog,
/// and the per-administrator read/update/template operations.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobilePermissionsCoverageS08Tests
{
    private const string BasePath = "/api/v1/mobile/platform/permissions";

    private static string SuperAdminToken(MobileApiCoverageS08Factory factory,
        MobileApiSeedCoverageS08.SuperAdminSeed seed) =>
        factory.CreateToken(seed.AccountId, "superadmin", email: MobileApiCoverageS08Factory.SuperAdminEmail,
            securityStamp: seed.SecurityStamp, mfaVerifiedAt: DateTimeOffset.UtcNow);

    [Fact]
    public async Task Non_superadmin_is_forbidden_from_every_permission_endpoint()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "admin"));

        var adminId = Guid.NewGuid();
        var responses = new[]
        {
            await client.GetAsync(BasePath),
            await client.GetAsync($"{BasePath}/{adminId:D}"),
            await client.PutAsJsonAsync($"{BasePath}/{adminId:D}", new { permissions = new[] { AdminPermissions.ManageAdmins } }),
            await client.PostAsync($"{BasePath}/{adminId:D}/templates/full", null)
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    [Fact]
    public async Task Superadmin_without_the_manage_admins_grant_is_forbidden()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        var client = factory.CreateClient(SuperAdminToken(factory, seed));

        var catalog = await client.GetAsync(BasePath);
        var update = await client.PutAsJsonAsync($"{BasePath}/{Guid.NewGuid():D}",
            new { permissions = new[] { AdminPermissions.ManageAdmins } });

        Assert.Equal(HttpStatusCode.Forbidden, catalog.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
    }

    [Fact]
    public async Task Superadmin_reads_the_permission_catalog_and_templates()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var client = factory.CreateClient(SuperAdminToken(factory, seed));

        var response = await client.GetAsync(BasePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PermissionCatalogEnvelope>();
        Assert.NotNull(body);
        Assert.Equal(AdminPermissions.All.Count, body.Permissions.Count);
        Assert.Equal(4, body.Templates.Count);
        Assert.Contains(body.Templates, template => template.Key == "full");
    }

    [Fact]
    public async Task Permission_writes_validate_the_admin_id_and_permission_keys()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var client = factory.CreateClient(SuperAdminToken(factory, seed));

        var badId = await client.GetAsync($"{BasePath}/not-a-guid");
        var unknownPermission = await client.PutAsJsonAsync($"{BasePath}/{Guid.NewGuid():D}",
            new { permissions = new[] { "not.a.real.permission" } });
        var badTemplate = await client.PostAsync($"{BasePath}/{Guid.NewGuid():D}/templates/nope", null);

        Assert.Equal(HttpStatusCode.BadRequest, badId.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownPermission.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badTemplate.StatusCode);
    }

    [Fact]
    public async Task Missing_administrator_is_a_not_found_result()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var client = factory.CreateClient(SuperAdminToken(factory, seed));
        var missing = Guid.NewGuid();

        var read = await client.GetAsync($"{BasePath}/{missing:D}");
        var update = await client.PutAsJsonAsync($"{BasePath}/{missing:D}",
            new { permissions = new[] { AdminPermissions.ManageAdmins } });
        var template = await client.PostAsync($"{BasePath}/{missing:D}/templates/full", null);

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, template.StatusCode);
    }

    [Fact]
    public async Task Superadmin_reads_updates_and_applies_a_template_to_an_administrator()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var buildingId = await factory.SeedBuildingAsync();
        var admin = await factory.SeedAdminAsync(buildingId);
        var client = factory.CreateClient(SuperAdminToken(factory, seed));
        var adminId = admin.AccountId.ToString("D");

        var read = await client.GetAsync($"{BasePath}/{adminId}");
        var update = await client.PutAsJsonAsync($"{BasePath}/{adminId}",
            new { permissions = new[] { AdminPermissions.ManageResidents, AdminPermissions.ManageResidents } });
        var template = await client.PostAsync($"{BasePath}/{adminId}/templates/FINANCIAL", null);
        var superTemplate = await client.PostAsync($"{BasePath}/{adminId}/templates/super", null);
        var maintenanceTemplate = await client.PostAsync($"{BasePath}/{adminId}/templates/maintenance", null);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal(HttpStatusCode.OK, superTemplate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, maintenanceTemplate.StatusCode);
        var templateBody = await template.Content.ReadFromJsonAsync<TemplateEnvelope>();
        Assert.NotNull(templateBody);
        Assert.Equal("FINANCIAL", templateBody.Template);
        Assert.Equal(AdminPermissions.TemplateAdminFinancial.Count, templateBody.Permissions.Count);
    }

    private sealed record PermissionCatalogEnvelope(
        List<PermissionEntry> Permissions, List<TemplateEntry> Templates);
    private sealed record PermissionEntry(string Key, string Label, string Description, string Category);
    private sealed record TemplateEntry(string Key, List<string> Permissions);
    private sealed record TemplateEnvelope(string Template, List<string> Permissions);
}
