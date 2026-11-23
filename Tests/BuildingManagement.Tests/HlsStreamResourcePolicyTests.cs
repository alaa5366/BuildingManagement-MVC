using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class HlsStreamResourcePolicyTests
{
    [Theory]
    [InlineData("index.m3u8", "index.m3u8")]
    [InlineData("segment_01.m4s", "segment_01.m4s")]
    [InlineData("audio/track-01.aac", "audio/track-01.aac")]
    public void Accepts_safe_relative_hls_resources(string input, string expected)
    {
        Assert.True(HlsStreamResourcePolicy.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("../secrets.txt")]
    [InlineData("%2e%2e/secret.txt")]
    [InlineData("segments%2f..%2fsecret.txt")]
    [InlineData("/absolute/path")]
    [InlineData("C:/windows/win.ini")]
    [InlineData("\\\\server\\share\\secret")]
    [InlineData("index.m3u8?token=1")]
    [InlineData("index.m3u8#fragment")]
    [InlineData("folder//segment.ts")]
    [InlineData(".")]
    [InlineData(" ")]
    public void Rejects_traversal_absolute_or_ambiguous_hls_resources(string input)
    {
        Assert.False(HlsStreamResourcePolicy.TryNormalize(input, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }
}
