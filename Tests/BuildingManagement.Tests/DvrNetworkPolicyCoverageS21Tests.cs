using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for <see cref="DvrNetworkPolicy"/>: the full IPv4/IPv6 private-address
/// matrix (unique local, link-local, multicast, site-local, IPv4-mapped) and the
/// relative RTSP path validation rules.
/// </summary>
public sealed class DvrNetworkPolicyCoverageS21Tests
{
    [Theory]
    [InlineData("10.0.0.1", 554, true)]
    [InlineData("172.16.0.1", 554, true)]
    [InlineData("172.31.255.254", 554, true)]
    [InlineData("192.168.1.10", 65535, true)]
    [InlineData("fc00::1", 554, true)]
    [InlineData("fd12:3456:789a::1", 554, true)]
    [InlineData("::ffff:192.168.1.5", 554, true)]
    [InlineData("::ffff:10.1.2.3", 554, true)]
    [InlineData("0.0.0.0", 554, false)]
    [InlineData("11.0.0.1", 554, false)]
    [InlineData("172.15.255.255", 554, false)]
    [InlineData("172.32.0.1", 554, false)]
    [InlineData("192.169.0.1", 554, false)]
    [InlineData("192.168.1.10", -1, false)]
    [InlineData("192.168.1.10", 70000, false)]
    [InlineData("::", 554, false)]
    [InlineData("::1", 554, false)]
    [InlineData("fe80::1", 554, false)]
    [InlineData("ff02::1", 554, false)]
    [InlineData("fec0::1", 554, false)]
    [InlineData("2001:db8::1", 554, false)]
    [InlineData("::ffff:8.8.8.8", 554, false)]
    [InlineData(null, 554, false)]
    [InlineData("", 554, false)]
    public void IsAllowedEndpoint_RestrictsToPrivateNetworkLiterals(string? host, int port, bool expected)
        => Assert.Equal(expected, DvrNetworkPolicy.IsAllowedEndpoint(host, port));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("Streaming/Channels/101", true)]
    [InlineData("cam/realmonitor?channel=1&subtype=0", true)]
    [InlineData("onvif1", true)]
    [InlineData("a//b", true)]
    [InlineData(".", false)]
    [InlineData("..", false)]
    [InlineData("./a", false)]
    [InlineData("a/./b", false)]
    [InlineData("a/../b", false)]
    [InlineData("a b", false)]
    [InlineData("a#b", false)]
    [InlineData("a:b", false)]
    [InlineData("a%b", false)]
    [InlineData("a\\b", false)]
    [InlineData("line\rbreak", false)]
    [InlineData("line\nbreak", false)]
    [InlineData("http://192.168.1.1/stream", false)]
    public void IsSafeRelativeRtspPath_AcceptsOnlyRelativeStreamPaths(string? path, bool expected)
        => Assert.Equal(expected, DvrNetworkPolicy.IsSafeRelativeRtspPath(path));

    [Fact]
    public void IsSafeRelativeRtspPath_AcceptsExactly256Characters()
        => Assert.True(DvrNetworkPolicy.IsSafeRelativeRtspPath(new string('a', 256)));

    [Fact]
    public void IsSafeRelativeRtspPath_RejectsMoreThan256Characters()
        => Assert.False(DvrNetworkPolicy.IsSafeRelativeRtspPath(new string('a', 257)));
}
