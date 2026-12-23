using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Globalization;
using Xunit;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;
using Microsoft.IdentityModel.Tokens;

namespace BuildingManagement.Mobile.Tests;

public sealed class MobileTokenIssuerTests
{
    [Fact]
    public void Create_issues_short_lived_token_with_server_selected_scope()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-only-signing-key-at-least-32-bytes-long"));
        var issuer = new MobileTokenIssuer(key, "issuer-test", "audience-test", 10);
        var auth = AuthResult.Ok("account-123", "resident", "", "Resident Name", ["BLD-001"], "APT-12", permissions: ["maintenance.read"]);
        auth.SecurityStamp = "stamp-1";
        auth.UsesTargetIdentity = true;
        auth.TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var context = new MobileContextDto("resident", "Resident Name", "BLD-001", "APT-12", auth.TenantId, ["maintenance.read"]);

        var result = issuer.Create(auth, context);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.AccessToken);

        Assert.Equal("issuer-test", jwt.Issuer);
        Assert.Contains(jwt.Audiences, x => x == "audience-test");
        Assert.Equal("account-123", jwt.Claims.Single(x => x.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal("resident", jwt.Claims.Single(x => x.Type == ClaimTypes.Role).Value);
        Assert.Equal("BLD-001", jwt.Claims.Single(x => x.Type == "building_id").Value);
        Assert.Equal("APT-12", jwt.Claims.Single(x => x.Type == "apartment_id").Value);
        Assert.Equal("stamp-1", jwt.Claims.Single(x => x.Type == "security_stamp").Value);
        Assert.Equal("stamp-1", jwt.Claims.Single(x => x.Type == "securityStamp").Value);
        Assert.True(result.ExpiresAtUtc > DateTimeOffset.UtcNow);
        Assert.True(result.ExpiresAtUtc <= DateTimeOffset.UtcNow.AddMinutes(11));
        Assert.NotEqual(result.AccessToken, result.RefreshToken);
    }

    [Fact]
    public void Create_keeps_the_context_role_separate_from_the_authentication_role()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-only-signing-key-at-least-32-bytes-long"));
        var issuer = new MobileTokenIssuer(key, "issuer-test", "audience-test", 10);
        var auth = AuthResult.Ok("account-789", "resident", "", "Resident", ["BLD-001"], "APT-12");
        auth.SecurityStamp = "stamp";
        auth.UsesTargetIdentity = true;
        var context = new MobileContextDto("admin", "Resident", "BLD-001", "APT-12", null, []);

        var result = issuer.Create(auth, context);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.AccessToken);

        Assert.Equal("resident", jwt.Claims.Single(x => x.Type == ClaimTypes.Role).Value);
        Assert.Equal("admin", jwt.Claims.Single(x => x.Type == "context_role").Value);
    }

    [Fact]
    public void Refresh_session_restores_server_validated_role_scope()
    {
        var tenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var session = new RefreshSession(Guid.NewGuid(), "account-123", "device-1", "BLD-001", "APT-12",
            "resident", "stamp-2", "resident@example.test", "Resident", tenantId, System.Text.Json.JsonSerializer.Serialize(new[] { "maintenance.read" }), MfaVerifiedAtUtc: null);

        var auth = session.ToAuthResult();

        Assert.True(auth.Success);
        Assert.True(auth.UsesTargetIdentity);
        Assert.Equal("account-123", auth.Uid);
        Assert.Equal("resident", auth.Role);
        Assert.Equal("stamp-2", auth.SecurityStamp);
        Assert.Equal(tenantId, auth.TenantId);
        Assert.Equal(["BLD-001"], auth.BuildingIds);
        Assert.Equal("APT-12", auth.ApartmentId);
        Assert.Contains("maintenance.read", auth.Permissions);
    }

    [Fact]
    public void SuperAdmin_token_carries_mfa_timestamp_without_tenant_or_building_scope()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-only-signing-key-at-least-32-bytes-long"));
        var issuer = new MobileTokenIssuer(key, "issuer-test", "audience-test", 10);
        var auth = AuthResult.Ok("account-456", "superadmin", "platform@example.test", "Platform Admin", [],
            permissions: ["buildings.manage"]);
        auth.SecurityStamp = "platform-stamp";
        auth.UsesTargetIdentity = true;
        var verifiedAt = DateTimeOffset.UtcNow;
        var context = new MobileContextDto("superadmin", "Platform Admin", null, null, null, ["buildings.manage"]);

        var result = issuer.Create(auth, context, verifiedAt);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.AccessToken);

        Assert.Equal("superadmin", jwt.Claims.Single(x => x.Type == ClaimTypes.Role).Value);
        Assert.Equal(verifiedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            jwt.Claims.Single(x => x.Type == "mfaVerifiedAtUtc").Value);
        Assert.DoesNotContain(jwt.Claims, x => x.Type == "building_id");
        Assert.DoesNotContain(jwt.Claims, x => x.Type == "tenant_id");
    }

    [Fact]
    public void SuperAdmin_mfa_challenge_restores_global_context_without_building_or_tenant()
    {
        var challenge = new MobileMfaChallenge(Guid.NewGuid(), "account-789", "device-1234567890123456",
            "superadmin", "stamp", "platform@example.test", "Platform Admin", "", null, null,
            System.Text.Json.JsonSerializer.Serialize(new[] { "buildings.manage" }));

        var auth = challenge.ToAuthResult();
        var context = challenge.ToContext();

        Assert.True(auth.Success);
        Assert.True(auth.UsesTargetIdentity);
        Assert.Equal("superadmin", auth.Role);
        Assert.Empty(auth.BuildingIds);
        Assert.Null(auth.TenantId);
        Assert.Null(context.BuildingId);
        Assert.Null(context.TenantId);
        Assert.Contains("buildings.manage", context.Permissions);
    }
    [Fact]
    public void Refresh_token_is_opaque_and_random_per_session()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-only-signing-key-at-least-32-bytes-long"));
        var issuer = new MobileTokenIssuer(key, "issuer-test", "audience-test", 10);
        var auth = AuthResult.Ok("account-123", "admin", "", "Admin", ["BLD-001"]);
        auth.SecurityStamp = "stamp-1";
        auth.UsesTargetIdentity = true;
        var context = new MobileContextDto("admin", "Admin", "BLD-001", null, null, []);

        var first = issuer.Create(auth, context);
        var second = issuer.Create(auth, context);

        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(48, Convert.FromBase64String(first.RefreshToken).Length);
    }
}
