using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the public robots.txt and sitemap.xml endpoints of <see cref="SeoController"/>.
/// </summary>
public sealed class SeoControllerTests
{
    private const string BaseUrl = "https://example.com";

    private static SeoController CreateController(string? publicBaseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PublicSite:BaseUrl"] = publicBaseUrl
            })
            .Build();
        return new SeoController(configuration);
    }

    [Fact]
    public void Robots_ReturnsCrawlerInstructionsAndTheSitemapLocation()
    {
        var result = Assert.IsType<ContentResult>(CreateController(BaseUrl).Robots());

        Assert.Equal("text/plain; charset=utf-8", result.ContentType);
        var content = Assert.IsType<string>(result.Content);
        Assert.Contains("User-agent: *", content);
        Assert.Contains("Allow: /", content);
        Assert.Contains("Disallow: /Account/", content);
        Assert.Contains("Disallow: /Admin/", content);
        Assert.Contains("Disallow: /SuperAdmin/", content);
        Assert.Contains("Disallow: /api/", content);
        Assert.Contains("Disallow: /DemoRequest/Thanks", content);
        Assert.Contains("Sitemap: https://example.com/sitemap.xml", content);
    }

    [Fact]
    public void Robots_UsesOnlyTheAuthorityOfTheConfiguredBaseUrl()
    {
        var content = Assert.IsType<string>(
            Assert.IsType<ContentResult>(CreateController("https://example.com/portal/").Robots()).Content);

        Assert.Contains("Sitemap: https://example.com/sitemap.xml", content);
        Assert.DoesNotContain("/portal", content);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    public void Robots_WithInvalidBaseUrl_Throws(string? publicBaseUrl)
    {
        Assert.Throws<InvalidOperationException>(() => CreateController(publicBaseUrl).Robots());
    }

    [Fact]
    public void Sitemap_ReturnsXmlWithAllPublicPages()
    {
        var result = Assert.IsType<ContentResult>(CreateController(BaseUrl).Sitemap());

        Assert.Equal("application/xml; charset=utf-8", result.ContentType);
        var content = Assert.IsType<string>(result.Content);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", content);
        Assert.Contains("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">", content);
        Assert.Contains("<loc>https://example.com/</loc><changefreq>weekly</changefreq><priority>1.0</priority>", content);
        Assert.Contains("<loc>https://example.com/Help</loc><changefreq>monthly</changefreq><priority>0.7</priority>", content);
        Assert.Contains("<loc>https://example.com/Home/Privacy</loc><changefreq>yearly</changefreq><priority>0.3</priority>", content);
        Assert.Contains("<loc>https://example.com/DemoRequest</loc><changefreq>monthly</changefreq><priority>0.8</priority>", content);
        Assert.EndsWith("</urlset>", content);
    }

    [Fact]
    public void Sitemap_UsesOnlyTheAuthorityOfTheConfiguredBaseUrl()
    {
        var content = Assert.IsType<string>(
            Assert.IsType<ContentResult>(CreateController("https://example.com/portal").Sitemap()).Content);

        Assert.Contains("<loc>https://example.com/</loc>", content);
        Assert.DoesNotContain("/portal", content);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    public void Sitemap_WithInvalidBaseUrl_Throws(string? publicBaseUrl)
    {
        Assert.Throws<InvalidOperationException>(() => CreateController(publicBaseUrl).Sitemap());
    }
}
