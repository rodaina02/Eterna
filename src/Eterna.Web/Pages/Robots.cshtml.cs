using Eterna.Application.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Eterna.Web.Hosting;

namespace Eterna.Web.Pages;

public sealed class RobotsModel : PageModel
{
    private readonly SiteOptions _site;

    public RobotsModel(IOptions<SiteOptions> site, IOptions<PreviewAccessOptions> preview, IOptions<PublicLaunchOptions> launch)
    {
        _site = site.Value;
        CrawlAllowed = !preview.Value.Enabled || launch.Value.Enabled;
    }
    public bool CrawlAllowed { get; }

    public string SitemapUrl => string.IsNullOrWhiteSpace(_site.CanonicalBaseUrl)
        ? $"{Request.Scheme}://{Request.Host}/sitemap.xml"
        : $"{_site.CanonicalBaseUrl.TrimEnd('/')}/sitemap.xml";

    public IActionResult OnGet()
    {
        Response.ContentType = "text/plain; charset=utf-8";
        return Page();
    }
}
