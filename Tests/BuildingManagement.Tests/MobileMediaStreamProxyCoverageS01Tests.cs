using System.Net;
using System.Net.Http.Headers;

namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the HLS stream proxy in <c>MobileApiRegistration.Media2.cs</c>:
/// stream-token validation, resource policy, configuration guards, playlist rewriting
/// (segment, key and invalid references), upstream failures and media segment responses.
/// </summary>
public sealed class MobileMediaStreamProxyCoverageS01Tests
{
    private const string StreamRoute = "/api/v1/mobile/media/stream";

    private static string ValidToken(MobileMediaHarnessCoverageS01 harness) =>
        harness.StreamTokens.Create(Guid.NewGuid().ToString("N"), TimeSpan.FromMinutes(5));

    private static async Task<(int Status, string Body)> GetStreamAsync(
        MobileMediaHarnessCoverageS01 harness, string token, string resource) =>
        await harness.InvokeAsync("GET", StreamRoute, harness.CreateAnonymousPrincipal(),
            query: new Dictionary<string, string> { ["token"] = token, ["resource"] = resource });

    private static async Task<(int Status, string Body, string? ContentType)> GetStreamWithContentTypeAsync(
        MobileMediaHarnessCoverageS01 harness, string token, string resource) =>
        await harness.InvokeWithContentTypeAsync("GET", StreamRoute, harness.CreateAnonymousPrincipal(),
            query: new Dictionary<string, string> { ["token"] = token, ["resource"] = resource });

    [Fact]
    public async Task Stream_proxy_rejects_an_invalid_token()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await GetStreamAsync(harness, "not-a-token", "index.m3u8");

        Assert.Equal(401, response.Status);
    }

    [Fact]
    public async Task Stream_proxy_rejects_an_unsafe_resource()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await GetStreamAsync(harness, ValidToken(harness), "../escape.ts");

        Assert.Equal(400, response.Status);
        Assert.Contains("invalid-stream-resource", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stream_proxy_returns_503_when_the_stream_server_is_not_configured()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync(hlsConfigured: false);

        var response = await GetStreamAsync(harness, ValidToken(harness), "index.m3u8");

        Assert.Equal(503, response.Status);
    }

    [Fact]
    public async Task Stream_proxy_returns_502_when_the_upstream_call_fails()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        harness.StreamHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var response = await GetStreamAsync(harness, ValidToken(harness), "index.m3u8");

        Assert.Equal(502, response.Status);
    }

    [Fact]
    public async Task Stream_proxy_rewrites_playlist_references()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        const string playlist =
            "#EXTM3U\r\n#EXT-X-VERSION:3\r\n#EXT-X-KEY:METHOD=AES-128,URI=\"key.bin\"\r\n" +
            "#EXTINF:10.0,\r\nsegment0.ts\r\n#EXTINF:10.0,\r\n../outside.ts\r\n" +
            "#EXTINF:10.0,\r\nbad path!.ts\r\n#EXT-X-MAP:URI=\"http://evil.example/init.mp4\"\r\n#EXT-X-ENDLIST\r\n";
        harness.StreamHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(playlist)
        };

        var response = await GetStreamWithContentTypeAsync(harness, ValidToken(harness), "index.m3u8");

        Assert.True(response.Status == 200, response.Body);
        Assert.Equal("application/vnd.apple.mpegurl", response.ContentType);
        Assert.Contains("#EXT-X-KEY:METHOD=AES-128,URI=\"/api/v1/mobile/media/stream?token=", response.Body, StringComparison.Ordinal);
        Assert.Contains("resource=key.bin", response.Body, StringComparison.Ordinal);
        Assert.Contains("resource=segment0.ts", response.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("outside.ts", response.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("bad path", response.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", response.Body, StringComparison.Ordinal);
        Assert.Single(harness.StreamHandler.Requests);
        Assert.EndsWith("/index.m3u8", harness.StreamHandler.Requests[0].RequestUri!.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stream_proxy_returns_502_for_an_oversized_playlist()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        harness.StreamHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(new string('#', (512 * 1024) + 1))
        };

        var response = await GetStreamAsync(harness, ValidToken(harness), "index.m3u8");

        Assert.Equal(502, response.Status);
    }

    [Fact]
    public async Task Stream_proxy_serves_media_segments_with_their_content_type()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        harness.StreamHandler.Responder = _ =>
        {
            var content = new ByteArrayContent([1, 2, 3]);
            content.Headers.ContentType = new MediaTypeHeaderValue("video/mp2t");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        };

        var response = await GetStreamWithContentTypeAsync(harness, ValidToken(harness), "segment0.ts");

        Assert.Equal(200, response.Status);
        Assert.Equal("video/mp2t", response.ContentType);
        Assert.Equal(3, response.Body.Length);
    }

    [Fact]
    public async Task Stream_proxy_falls_back_to_octet_stream_for_unknown_content_types()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        harness.StreamHandler.Responder = _ =>
        {
            var content = new ByteArrayContent([1, 2, 3]);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        };

        var response = await GetStreamWithContentTypeAsync(harness, ValidToken(harness), "segment0.ts");

        Assert.Equal(200, response.Status);
        Assert.Equal("application/octet-stream", response.ContentType);
    }

    [Fact]
    public async Task Stream_proxy_returns_502_for_an_empty_segment()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        harness.StreamHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([])
        };

        var response = await GetStreamAsync(harness, ValidToken(harness), "segment0.ts");

        Assert.Equal(502, response.Status);
    }
}
