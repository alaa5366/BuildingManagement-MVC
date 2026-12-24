using System.Net;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="MediaMtxService"/>: path registration reconciliation
/// (replace then add fallback), delete semantics, transport failures and the RTSP
/// URL policy. HTTP traffic is served by an in-memory stub handler.
/// </summary>
public sealed class MediaMtxServiceCoverageS16
{
    private static MediaMtxService CreateService(
        HttpMessageHandler handler, string? apiUrl = "http://mediamtx.test:9997/")
    {
        var settings = apiUrl is null
            ? Array.Empty<KeyValuePair<string, string?>>()
            : [new KeyValuePair<string, string?>("MediaMtx:ApiUrl", apiUrl)];
        return new MediaMtxService(
            new HttpClient(handler),
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            NullLogger<MediaMtxService>.Instance);
    }

    [Fact]
    public async Task AddOrUpdatePath_replaces_the_existing_path()
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        var service = CreateService(handler);

        Assert.True(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("http://mediamtx.test:9997/v3/config/paths/replace/cam-1", request.Uri);
        Assert.Contains("rtsp://10.0.0.5:554/stream", request.Body);
        Assert.Contains("sourceOnDemand", request.Body);
    }

    [Fact]
    public async Task AddOrUpdatePath_falls_back_to_add_when_replace_is_missing()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, HttpStatusCode.OK);
        var service = CreateService(handler);

        Assert.True(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));

        Assert.Equal(2, handler.Requests.Count);
        Assert.Contains("/v3/config/paths/replace/cam-1", handler.Requests[0].Uri);
        Assert.Contains("/v3/config/paths/add/cam-1", handler.Requests[1].Uri);
    }

    [Fact]
    public async Task AddOrUpdatePath_returns_false_when_replace_fails()
    {
        var handler = new StubHandler(HttpStatusCode.BadRequest);
        var service = CreateService(handler);

        Assert.False(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AddOrUpdatePath_returns_false_when_add_fails_after_not_found()
    {
        var handler = new StubHandler(HttpStatusCode.NotFound, HttpStatusCode.InternalServerError);
        var service = CreateService(handler);

        Assert.False(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task AddOrUpdatePath_returns_false_when_the_transport_throws()
    {
        var service = CreateService(new ThrowingHandler());

        Assert.False(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cam/1")]
    [InlineData("cam 1")]
    [InlineData("cam.1")]
    [InlineData("cam#1")]
    [InlineData("camera:1")]
    public async Task AddOrUpdatePath_rejects_invalid_path_names(string pathName)
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        var service = CreateService(handler);

        Assert.False(await service.AddOrUpdatePathAsync(pathName, "rtsp://10.0.0.5:554/stream"));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AddOrUpdatePath_rejects_path_names_longer_than_128_characters()
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        var service = CreateService(handler);

        Assert.False(await service.AddOrUpdatePathAsync(new string('a', 129), "rtsp://10.0.0.5:554/stream"));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task AddOrUpdatePath_uses_the_default_media_server_url_when_not_configured()
    {
        var handler = new StubHandler(HttpStatusCode.OK);
        var service = CreateService(handler, apiUrl: null);

        Assert.True(await service.AddOrUpdatePathAsync("cam-1", "rtsp://10.0.0.5:554/stream"));

        Assert.StartsWith("http://mediamtx:9997/v3/config/paths/replace/", Assert.Single(handler.Requests).Uri);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task DeletePath_succeeds_for_success_and_missing_responses(HttpStatusCode status)
    {
        var handler = new StubHandler(status);
        var service = CreateService(handler);

        Assert.True(await service.DeletePathAsync("cam-1"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("http://mediamtx.test:9997/v3/config/paths/delete/cam-1", request.Uri);
    }

    [Fact]
    public async Task DeletePath_returns_false_when_the_server_rejects_it()
    {
        var service = CreateService(new StubHandler(HttpStatusCode.InternalServerError));

        Assert.False(await service.DeletePathAsync("cam-1"));
    }

    [Fact]
    public async Task DeletePath_returns_false_when_the_transport_throws()
    {
        var service = CreateService(new ThrowingHandler());

        Assert.False(await service.DeletePathAsync("cam-1"));
    }

    [Theory]
    [InlineData("8.8.8.8", 554, "stream")]
    [InlineData("192.168.1.10", 0, "stream")]
    [InlineData("192.168.1.10", 554, "../secret")]
    [InlineData("192.168.1.10", 554, "rtsp://evil.example/stream")]
    public void BuildRtspUrl_rejects_endpoints_or_paths_outside_the_policy(string ip, int port, string path)
    {
        Assert.Throws<ArgumentException>(() => MediaMtxService.BuildRtspUrl(ip, port, "user", "pass", path));
    }

    [Fact]
    public void BuildRtspUrl_includes_escaped_credentials_when_configured()
    {
        var url = MediaMtxService.BuildRtspUrl(
            "192.168.1.10", 554, "user@domain", "pa:ss", "/live/ch1");

        Assert.Equal("rtsp://user%40domain:pa%3Ass@192.168.1.10:554/live/ch1", url);
    }

    [Fact]
    public void BuildRtspUrl_omits_credentials_when_username_is_empty()
    {
        var url = MediaMtxService.BuildRtspUrl(
            "192.168.1.10", 554, "", "ignored", "live/ch1");

        Assert.Equal("rtsp://192.168.1.10:554/live/ch1", url);
    }

    [Theory]
    [InlineData("HIKVISION", 2, "Streaming/Channels/201")]
    [InlineData("Dahua", 3, "cam/realmonitor?channel=3&subtype=0")]
    [InlineData("ONVIF", 1, "onvif1")]
    [InlineData("other", 4, "ch4")]
    public void GetDefaultRtspPath_is_case_insensitive(string brand, int channel, string expected)
    {
        Assert.Equal(expected, MediaMtxService.GetDefaultRtspPath(brand, channel));
    }

    private sealed record CapturedRequest(string Method, string Uri, string Body);

    private sealed class StubHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _statuses = new(statuses);

        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? ""
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new CapturedRequest(request.Method.Method, request.RequestUri!.ToString(), body));
            var status = _statuses.Count > 0 ? _statuses.Dequeue() : HttpStatusCode.OK;
            return new HttpResponseMessage(status) { Content = new StringContent("media-server-error") };
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("media server unreachable");
    }
}
