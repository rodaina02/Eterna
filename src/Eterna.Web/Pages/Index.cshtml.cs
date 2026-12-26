using Eterna.Application.Abstractions;
using Eterna.Web.Content;
using Eterna.Web.ViewModels;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Eterna.Web.Pages;

public sealed class IndexModel : PageModel
{
    private readonly IClientRepository _clients;
    private readonly ILogger<IndexModel> _logger;

    public IndexModel(IClientRepository clients, ILogger<IndexModel> logger)
    {
        _clients = clients;
        _logger = logger;
    }

    public HomePageViewModel Home { get; private set; } = new();

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "Eterna — Software, AI & Intelligent Systems";
        ViewData["Description"] =
            "Eterna is a software and AI solutions company building durable digital products and intelligent systems for modern enterprises.";
        ViewData["CanonicalPath"] = "/";
        ViewData["HeaderTheme"] = "black";
        ViewData["BodyTheme"] = "black";
        ViewData["MainClass"] = "site-main--home";

        Home = new HomePageViewModel
        {
            FeaturedWork = await LoadFeaturedWorkAsync(cancellationToken)
        };
    }

    private async Task<IReadOnlyList<WorkCardViewModel>> LoadFeaturedWorkAsync(CancellationToken cancellationToken)
    {
        try
        {
            var clients = await _clients.GetFeaturedAsync(cancellationToken);
            if (clients.Count == 0)
            {
                return HomeContent.KnownWork;
            }

            var bySlug = clients.ToDictionary(client => client.Slug, StringComparer.OrdinalIgnoreCase);

            return WorkContent.Clients
                .Select((project, index) =>
                {
                    bySlug.TryGetValue(project.Id, out var live);
                    var card = WorkContent.ToWorkCard(project, index);
                    if (live is null)
                    {
                        return card;
                    }

                    return new WorkCardViewModel
                    {
                        Client = live.Name,
                        Industry = live.Industry,
                        Label = card.Label,
                        Index = card.Index,
                        Href = card.Href,
                        Modifier = card.Modifier,
                        ShortDescription = card.ShortDescription,
                        WebsiteUrl = card.WebsiteUrl,
                        ProjectStatus = card.ProjectStatus,
                        Media = card.Media,
                        LogoSrc = card.LogoSrc,
                        LogoWidth = card.LogoWidth,
                        LogoHeight = card.LogoHeight
                    };
                })
                .ToList();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(
                "Featured client lookup failed ({ExceptionType}). Falling back to static homepage work catalog.",
                exception.GetType().Name);
            return HomeContent.KnownWork;
        }
    }
}
