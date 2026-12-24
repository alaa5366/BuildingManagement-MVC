using System.Text;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="MobileStreamTokenService"/>: secret-key resolution
/// (encryption secret, QR fallback, development default), round trips, expiry,
/// signature tampering and malformed token payloads.
/// </summary>
public sealed class MobileStreamTokenServiceCoverageS16
{
    private static MobileStreamTokenService CreateService(params (string Key, string Value)[] settings) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build());

    private static string Encode(string value) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(value))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Decode(string token)
    {
        var padded = token.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(padded));
    }

    private static string FutureExpiry() =>
        DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString();

    [Fact]
    public void Round_trips_the_camera_identifier()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        var token = service.Create("camera-01", TimeSpan.FromMinutes(5));

        Assert.True(service.TryValidate(token, out var cameraId));
        Assert.Equal("camera-01", cameraId);
        Assert.DoesNotContain('=', token);
        Assert.DoesNotContain('+', token);
        Assert.DoesNotContain('/', token);
    }

    [Fact]
    public void Expired_tokens_are_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        var token = service.Create("camera-01", TimeSpan.FromSeconds(-5));

        Assert.False(service.TryValidate(token, out _));
    }

    [Fact]
    public void Tokens_signed_with_another_key_are_rejected()
    {
        var issuer = CreateService(("Encryption:SecretKey", "key-a"));
        var validator = CreateService(("Encryption:SecretKey", "key-b"));

        Assert.False(validator.TryValidate(issuer.Create("camera-01", TimeSpan.FromMinutes(5)), out _));
    }

    [Fact]
    public void Tampered_signature_is_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));
        var token = service.Create("camera-01", TimeSpan.FromMinutes(5));
        // Tamper the middle of the token: the final base64url character can carry only
        // padding bits, so changing it is not guaranteed to change the decoded signature.
        var index = token.Length / 2;
        var tampered = token[..index] + (token[index] == 'A' ? 'B' : 'A') + token[(index + 1)..];

        Assert.False(service.TryValidate(tampered, out var cameraId));
        Assert.Equal("", cameraId);
    }

    [Fact]
    public void Extended_expiry_without_a_new_signature_is_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));
        var parts = Decode(service.Create("camera-01", TimeSpan.FromMinutes(5))).Split('|');
        var laterExpiry = DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds().ToString();

        Assert.False(service.TryValidate(Encode($"{parts[0]}|{laterExpiry}|{parts[2]}"), out _));
    }

    [Fact]
    public void Lowercased_signature_is_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));
        var parts = Decode(service.Create("camera-01", TimeSpan.FromMinutes(5))).Split('|');

        Assert.False(service.TryValidate(Encode($"{parts[0]}|{parts[1]}|{parts[2].ToLowerInvariant()}"), out _));
    }

    [Fact]
    public void Encryption_secret_takes_precedence_over_the_qr_secret()
    {
        var combined = CreateService(
            ("Encryption:SecretKey", "encryption-key"),
            ("Qr:SecretKey", "qr-key"));
        var encryptionOnly = CreateService(("Encryption:SecretKey", "encryption-key"));
        var qrOnly = CreateService(("Qr:SecretKey", "qr-key"));

        var token = combined.Create("camera-01", TimeSpan.FromMinutes(5));

        Assert.True(encryptionOnly.TryValidate(token, out _));
        Assert.False(qrOnly.TryValidate(token, out _));
    }

    [Fact]
    public void Falls_back_to_the_qr_secret()
    {
        var issuer = CreateService(("Qr:SecretKey", "qr-key"));
        var validator = CreateService(("Qr:SecretKey", "qr-key"));

        Assert.True(validator.TryValidate(issuer.Create("camera-01", TimeSpan.FromMinutes(5)), out _));
    }

    [Fact]
    public void Falls_back_to_the_development_default_key()
    {
        var issuer = CreateService();
        var validator = CreateService();

        Assert.True(validator.TryValidate(issuer.Create("camera-01", TimeSpan.FromMinutes(5)), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-base64!!!")]
    [InlineData("abc")]
    public void Malformed_tokens_are_rejected(string? token)
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        Assert.False(service.TryValidate(token, out var cameraId));
        Assert.Equal("", cameraId);
    }

    [Fact]
    public void Overlong_tokens_are_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        Assert.False(service.TryValidate(new string('a', 4097), out _));
    }

    [Theory]
    [InlineData("camera-01|9999999999")]
    [InlineData("camera-01|9999999999|sig|extra")]
    [InlineData("|9999999999|sig")]
    [InlineData("camera-01|not-a-number|sig")]
    [InlineData("camera-01|0|sig")]
    public void Structurally_invalid_payloads_are_rejected(string payload)
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        Assert.False(service.TryValidate(Encode(payload), out _));
    }

    [Fact]
    public void Camera_identifiers_longer_than_64_characters_are_rejected()
    {
        var service = CreateService(("Encryption:SecretKey", "unit-test-secret"));

        Assert.False(service.TryValidate(
            Encode($"{new string('a', 65)}|{FutureExpiry()}|sig"), out _));
    }
}
