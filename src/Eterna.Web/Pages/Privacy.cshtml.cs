using Microsoft.AspNetCore.Mvc.RazorPages;
using Eterna.Web.Hosting;
using Microsoft.Extensions.Options;

namespace Eterna.Web.Pages;

public sealed class PrivacyModel(IOptions<PublicLaunchOptions> launch) : PageModel
{
    public string? ApprovedNotice => launch.Value.Enabled ? launch.Value.ApprovedPrivacyNotice : null;
    public bool EvaluationMode => launch.Value.EvaluationEnabled;
    public bool EvaluationStorage => EvaluationMode && launch.Value.EvaluationStorageEnabled;
    public void OnGet()
    {
        ViewData["Title"] = "Privacy — Eterna";
        ViewData["Description"] = "Privacy information for Eterna.";
        ViewData["CanonicalPath"] = "/privacy";
        if (ApprovedNotice is null) ViewData["Robots"] = "noindex, nofollow";
        ViewData["HeaderTheme"] = "paper";
        ViewData["BodyTheme"] = "paper";
        ViewData["MainClass"] = "site-main--inner";
    }
}
