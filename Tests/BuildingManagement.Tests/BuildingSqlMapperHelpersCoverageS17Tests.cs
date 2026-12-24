using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using System.Text.Json;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for the internal helper methods of <see cref="BuildingSqlMapper"/>:
/// string cutting, timestamp parsing, audit payload projection and secret redaction.
/// </summary>
public sealed class BuildingSqlMapperHelpersCoverageS17Tests
{
    [Theory]
    [InlineData(null, 5, "")]
    [InlineData("", 5, "")]
    [InlineData("abc", 5, "abc")]
    [InlineData("abcde", 5, "abcde")]
    [InlineData("abcdef", 5, "abcde")]
    public void Cut_ClampsToTheMaximumLength(string? value, int max, string expected) =>
        Assert.Equal(expected, BuildingSqlMapper.Cut(value, max));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-timestamp")]
    public void ParseTs_ReturnsNullForMissingOrInvalidInput(string? value) =>
        Assert.Null(BuildingSqlMapper.ParseTs(value));

    [Fact]
    public void ParseTs_TruncatesToSecondsAndNormalizesToUtc()
    {
        var parsed = BuildingSqlMapper.ParseTs("2026-10-05T10:20:30.9876540Z");

        Assert.NotNull(parsed);
        Assert.Equal(new DateTime(2026, 10, 5, 10, 20, 30, DateTimeKind.Utc), parsed!.Value);
        Assert.Equal(DateTimeKind.Utc, parsed.Value.Kind);
    }

    [Fact]
    public void ParseTs_AssumesUniversalForTimestampsWithoutAnOffset()
    {
        var parsed = BuildingSqlMapper.ParseTs("2026-10-05 10:20:30");

        Assert.Equal(new DateTime(2026, 10, 5, 10, 20, 30, DateTimeKind.Utc), parsed);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("nothing sensitive here", "nothing sensitive here")]
    [InlineData("pin: 1234", "pin: [REDACTED]")]
    [InlineData("password:secret-value", "password:[REDACTED]")]
    [InlineData("token = \"abc-123\"", "token = [REDACTED]")]
    [InlineData("RecoveryCodes = 'a,b'", "RecoveryCodes = [REDACTED]")]
    [InlineData("Credential=abc; next", "Credential=[REDACTED]; next")]
    [InlineData("password has no separator", "password has no separator")]
    public void RedactAuditDetails_MasksSensitiveValues(string? source, string expected) =>
        Assert.Equal(expected, BuildingSqlMapper.RedactAuditDetails(source));

    [Theory]
    [InlineData((byte)0, "info")]
    [InlineData((byte)1, "warning")]
    [InlineData((byte)2, "error")]
    [InlineData((byte)3, "critical")]
    public void MapAggregateAuditEvent_MapsOutcomeToSeverity(byte outcome, string expected)
    {
        var source = new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            EventType = "building.updated",
            Outcome = outcome
        };

        Assert.Equal(expected, BuildingSqlMapper.MapAggregateAuditEvent(source).Severity);
    }

    [Fact]
    public void MapAggregateAuditEvent_RejectsNull() =>
        Assert.Throws<ArgumentNullException>(() =>
        {
            BuildingSqlMapper.MapAggregateAuditEvent(null!);
        });

    [Fact]
    public void MapAggregateAuditEvent_StringifiesNonStringValuesAndIgnoresNonNumericApartmentNumbers()
    {
        var source = new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            EventType = "building.updated",
            SafeDetailsJson = """{"label":42,"month":202610,"aptNumber":"12","buildingNumber":7}"""
        };

        var result = BuildingSqlMapper.MapAggregateAuditEvent(source);

        Assert.Equal("42", result.Label);
        Assert.Equal("202610", result.Month);
        Assert.Equal("7", result.BuildingNumber);
        Assert.Null(result.AptNumber);
    }

    [Fact]
    public void MapAggregateAuditEvent_TreatsNullJsonFieldsAsMissing()
    {
        var source = new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            EventType = "building.updated",
            SafeDetailsJson = """{"label":null,"aptNumber":null,"details":null}"""
        };

        var result = BuildingSqlMapper.MapAggregateAuditEvent(source);

        Assert.Equal("", result.Label);
        Assert.Equal("", result.Details);
        Assert.Null(result.AptNumber);
    }

    [Fact]
    public void MapAggregateAuditEvent_IgnoresFractionalApartmentNumbers()
    {
        var source = new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            EventType = "building.updated",
            SafeDetailsJson = """{"aptNumber":12.5}"""
        };

        Assert.Null(BuildingSqlMapper.MapAggregateAuditEvent(source).AptNumber);
    }

    [Fact]
    public void MapAggregateAuditEvent_ThrowsOnMalformedJson()
    {
        var source = new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            SafeDetailsJson = "{not-json"
        };

        Assert.ThrowsAny<JsonException>(() =>
        {
            BuildingSqlMapper.MapAggregateAuditEvent(source);
        });
    }
}
