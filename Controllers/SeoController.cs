using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Public search-engine discovery endpoints.</summary>
[AllowAnonymous]
public sealed class SeoController : Controller
{
    private readonly IConfiguration _configuration;

    public SeoController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <summary>Returns crawler instructions and the public sitemap location.</summary>
    [HttpGet("/robots.txt")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
    public IActionResult Robots()
    {
        var baseUrl = GetPublicBaseUrl();
        var content = $"""
            User-agent: *
            Allow: /
            Disallow: /Account/
            Disallow: /Admin/
            Disallow: /SuperAdmin/
            Disallow: /api/
            Disallow: /DemoRequest/Thanks
            Sitemap: {baseUrl}/sitemap.xml
            """;
        return Content(content, "text/plain; charset=utf-8");
    }

    /// <summary>Returns the XML sitemap containing public, indexable pages.</summary>
    [HttpGet("/sitemap.xml")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any)]
    public IActionResult Sitemap()
    {
        var baseUrl = GetPublicBaseUrl();
        var urls = new[]
        {
            (Path: "/", Frequency: "weekly", Priority: "1.0"),
            (Path: "/Help", Frequency: "monthly", Priority: "0.7"),
            (Path: "/Home/Privacy", Frequency: "yearly", Priority: "0.3"),
            (Path: "/DemoRequest", Frequency: "monthly", Priority: "0.8")
        };

        var entries = string.Join(Environment.NewLine, urls.Select(url =>
            $"  <url><loc>{System.Security.SecurityElement.Escape(baseUrl + url.Path)}</loc><changefreq>{url.Frequency}</changefreq><priority>{url.Priority}</priority></url>"));

        var xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + Environment.NewLine +
            "<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">" + Environment.NewLine +
            entries + Environment.NewLine +
            "</urlset>";

        return Content(xml, "application/xml; charset=utf-8");
    }

    private string GetPublicBaseUrl()
    {
        var configured = _configuration["PublicSite:BaseUrl"];
        if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("PublicSite:BaseUrl must be an absolute HTTP or HTTPS URL.");
        }

        return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
    }
}
