using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Additional coverage for <see cref="HlsStreamResourcePolicy.TryNormalize"/>:
/// percent-decoding before validation, control characters, encoded separators,
/// segment and depth limits and the maximum overall resource length.
/// </summary>
public sealed class HlsStreamResourcePolicyCoverageS16
{
    [Theory]
    [InlineData("a%2Fb", "a/b")]
    [InlineData("segment%2D1.ts", "segment-1.ts")]
    [InlineData("clip%5F01.m4s", "clip_01.m4s")]
    [InlineData("a.b-c_d/0.ts", "a.b-c_d/0.ts")]
    public void Accepts_safe_resources_and_normalizes_encoded_characters(string input, string expected)
    {
        Assert.True(HlsStreamResourcePolicy.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Fact]
    public void Accepts_eight_segments_and_128_character_segments()
    {
        var eightSegments = string.Join('/', Enumerable.Repeat(new string('a', 60), 8));
        var maxSegment = new string('b', 128);

        Assert.True(HlsStreamResourcePolicy.TryNormalize(eightSegments, out _));
        Assert.True(HlsStreamResourcePolicy.TryNormalize(maxSegment, out _));
    }

    [Fact]
    public void Accepts_a_path_at_the_maximum_length()
    {
        var nearLimit = string.Join('/', Enumerable.Repeat(new string('a', 127), 4));

        Assert.Equal(511, nearLimit.Length);
        Assert.True(HlsStreamResourcePolicy.TryNormalize(nearLimit, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/")]
    [InlineData("a/a/a/a/a/a/a/a/a")]
    [InlineData("a//b")]
    [InlineData("./a.ts")]
    [InlineData("a/../b.ts")]
    [InlineData("a%2F")]
    [InlineData("a%00b")]
    [InlineData("a%0Ab")]
    [InlineData("a%09b")]
    [InlineData("a%5Cb")]
    [InlineData("a%3Ab")]
    [InlineData("a%3Fb")]
    [InlineData("a%23b")]
    [InlineData("a b.ts")]
    [InlineData("100%.ts")]
    [InlineData("ملف.ts")]
    public void Rejects_ambiguous_encoded_or_unsupported_resources(string? resource)
    {
        Assert.False(HlsStreamResourcePolicy.TryNormalize(resource, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }

    [Fact]
    public void Rejects_resources_that_are_too_long_or_have_oversized_segments()
    {
        Assert.False(HlsStreamResourcePolicy.TryNormalize(new string('a', 513), out _));
        Assert.False(HlsStreamResourcePolicy.TryNormalize(new string('a', 129) + "/b", out _));
    }
}
