using Eterna.Application.Options;
using Eterna.Web.Navigation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Eterna.Web.Hosting;

namespace Eterna.Web.Pages;

public sealed class SitemapModel : PageModel
{
    private readonly SiteOptions _site;

    public SitemapModel(IOptions<SiteOptions> site, IOptions<PreviewAccessOptions> preview, IOptions<PublicLaunchOptions> launch)
    {
        _site = site.Value;
        Paths = launch.Value.Enabled ? [.. NavigationCatalog.PublicSitemapPaths, "/privacy"]
            : preview.Value.Enabled ? [] : NavigationCatalog.PublicSitemapPaths;
    }

    public IReadOnlyList<string> Paths { get; }

    public string BaseUrl => string.IsNullOrWhiteSpace(_site.CanonicalBaseUrl)
        ? $"{Request.Scheme}://{Request.Host}"
        : _site.CanonicalBaseUrl.TrimEnd('/');

    public IActionResult OnGet()
    {
        Response.ContentType = "application/xml; charset=utf-8";
        return Page();
    }
}
