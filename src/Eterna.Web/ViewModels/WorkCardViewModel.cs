namespace Eterna.Web.ViewModels;

public sealed class WorkCardViewModel
{
    public string Client { get; init; } = string.Empty;
    public string Industry { get; init; } = string.Empty;
    public string Label { get; init; } = "Client";
    public string Index { get; init; } = "";
    public string? Href { get; init; }
    public string? Modifier { get; init; }
    public string? ShortDescription { get; init; }
    public string? WebsiteUrl { get; init; }
    public string? ProjectStatus { get; init; }
    public ProjectMediaViewModel Media { get; init; } = new();
    public string? LogoSrc { get; init; }
    public int? LogoWidth { get; init; }
    public int? LogoHeight { get; init; }
}

/// <summary>Display media is opt-in per asset set. No unpublished URLs are rendered.</summary>
public sealed record ProjectMediaViewModel
{
    public ProjectMediaPublication Publication { get; init; } = ProjectMediaPublication.AwaitingAssets;
    public string? DesktopImage { get; init; }
    public string? MobileImage { get; init; }
    public string? Video { get; init; }
    public string? Poster { get; init; }
    public string? Credits { get; init; }
    public bool HasPublishedMedia => Publication == ProjectMediaPublication.Approved &&
        (!string.IsNullOrWhiteSpace(DesktopImage) || !string.IsNullOrWhiteSpace(MobileImage) ||
         (!string.IsNullOrWhiteSpace(Video) && !string.IsNullOrWhiteSpace(Poster)));
}

public enum ProjectMediaPublication
{
    AwaitingAssets,
    PendingReview,
    Approved
}
