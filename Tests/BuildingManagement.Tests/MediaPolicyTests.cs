using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

public class MediaPolicyTests
{
    // ---------------------------------------------------------------
    // HlsStreamResourcePolicy
    // ---------------------------------------------------------------
    [Theory]
    [InlineData("index.m3u8")]
    [InlineData("segment-1.ts")]
    [InlineData("sub/playlist.m3u8")]
    [InlineData("segment%2D1.ts")]
    public void Hls_AcceptsSafeRelativeResources(string resource)
    {
        Assert.True(HlsStreamResourcePolicy.TryNormalize(resource, out var normalized), resource);
        Assert.False(string.IsNullOrWhiteSpace(normalized));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/absolute.m3u8")]
    [InlineData("..")]
    [InlineData("a/../b")]
    [InlineData("a/./b")]
    [InlineData("%2e%2e%2fsecret")]
    [InlineData("dir\\file.ts")]
    [InlineData("http://example.com/index.m3u8")]
    [InlineData("index.m3u8?token=1")]
    [InlineData("index.m3u8#frag")]
    [InlineData("ملف.ts")]
    [InlineData("a//b")]
    public void Hls_RejectsTraversalAndAmbiguousResources(string? resource)
    {
        Assert.False(HlsStreamResourcePolicy.TryNormalize(resource, out var normalized));
        Assert.Equal("", normalized);
    }

    [Fact]
    public void Hls_RejectsLongResourcesAndDeepPaths()
    {
        Assert.False(HlsStreamResourcePolicy.TryNormalize(new string('a', 513), out _));
        Assert.False(HlsStreamResourcePolicy.TryNormalize(string.Join('/', Enumerable.Repeat("a", 9)), out _));
        Assert.False(HlsStreamResourcePolicy.TryNormalize(new string('a', 129) + ".ts", out _));
    }

    // ---------------------------------------------------------------
    // DvrNetworkPolicy.IsAllowedEndpoint
    // ---------------------------------------------------------------
    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.1.10")]
    [InlineData("fd00::1")]
    [InlineData("fc00::1")]
    [InlineData("::ffff:10.0.0.1")]
    public void Dvr_AllowsPrivateNetworkAddresses(string host)
    {
        Assert.True(DvrNetworkPolicy.IsAllowedEndpoint(host, 8554), host);
    }

    [Theory]
    [InlineData("127.0.0.1", 8554)]
    [InlineData("::1", 8554)]
    [InlineData("0.0.0.0", 8554)]
    [InlineData("::", 8554)]
    [InlineData("fe80::1", 8554)]
    [InlineData("ff02::1", 8554)]
    [InlineData("8.8.8.8", 8554)]
    [InlineData("172.32.0.1", 8554)]
    [InlineData("camera.local", 8554)]
    [InlineData("10.0.0.5", 0)]
    [InlineData("10.0.0.5", 70000)]
    [InlineData(null, 8554)]
    public void Dvr_RejectsPublicLoopbackOrInvalidEndpoints(string? host, int port)
    {
        Assert.False(DvrNetworkPolicy.IsAllowedEndpoint(host, port));
    }

    // ---------------------------------------------------------------
    // DvrNetworkPolicy.IsSafeRelativeRtspPath
    // ---------------------------------------------------------------
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("stream1")]
    [InlineData("/live/ch1")]
    [InlineData("live/ch1?token=abc&x=1")]
    public void Dvr_AcceptsSafeRelativeRtspPaths(string? path)
    {
        Assert.True(DvrNetworkPolicy.IsSafeRelativeRtspPath(path), path ?? "null");
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("a/../b")]
    [InlineData("a/./b")]
    [InlineData("a\\b")]
    [InlineData("line\rbreak")]
    [InlineData("line\nbreak")]
    [InlineData("rtsp://host/stream")]
    [InlineData("with space")]
    public void Dvr_RejectsUnsafeRtspPaths(string path)
    {
        Assert.False(DvrNetworkPolicy.IsSafeRelativeRtspPath(path), path);
    }

    [Fact]
    public void Dvr_RejectsOverlongRtspPath()
    {
        Assert.False(DvrNetworkPolicy.IsSafeRelativeRtspPath(new string('a', 257)));
    }
}
