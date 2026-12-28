using System.ComponentModel.DataAnnotations;
using Eterna.Web.Navigation;

namespace Eterna.Web.Hosting;

/// <summary>Explicit public release; preview credentials remain required for operational endpoints.</summary>
public sealed class PublicLaunchOptions
{
    public const string SectionName = "PublicLaunch";
    public bool Enabled { get; set; }
    public bool EvaluationEnabled { get; set; }
    public bool EvaluationStorageEnabled { get; set; }
    public bool AnonymousEnabled => Enabled || EvaluationEnabled;
    public string ApprovedPrivacyNotice { get; set; } = "";
    public bool ContactCollectionApproved { get; set; }

    public static void Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        var launch = configuration.GetSection(SectionName).Get<PublicLaunchOptions>() ?? new();
        if (!launch.AnonymousEnabled) return;

        if (!environment.IsProduction() || !configuration.GetValue<bool>("PreviewAccess:Enabled"))
            throw new InvalidOperationException("Public launch requires Production and operational access protection.");
        if (!Uri.TryCreate(configuration["Site:CanonicalBaseUrl"], UriKind.Absolute, out var origin)
            || origin.Scheme != Uri.UriSchemeHttps || origin.AbsolutePath != "/"
            || origin.UserInfo.Length != 0 || origin.Query.Length != 0 || origin.Fragment.Length != 0)
            throw new InvalidOperationException("Public launch requires a canonical HTTPS origin.");
        if (launch.EvaluationEnabled)
        {
            if (launch.Enabled || launch.ContactCollectionApproved
                || (configuration.GetValue<bool>("Contact:SubmissionsEnabled") && !launch.EvaluationStorageEnabled))
                throw new InvalidOperationException("Evaluation cannot enable production or real contact collection.");
            if (launch.EvaluationStorageEnabled && (!configuration.GetValue<bool>("Contact:SubmissionsEnabled")
                || configuration.GetValue("Contact:SendNotifications", true)))
                throw new InvalidOperationException("Evaluation storage requires submissions enabled and notifications disabled.");
            return;
        }
        if (string.IsNullOrWhiteSpace(launch.ApprovedPrivacyNotice))
            throw new InvalidOperationException("Public launch requires an approved privacy notice.");

        if (configuration.GetValue<bool>("Contact:SubmissionsEnabled")
            && !configuration.GetValue("Contact:SendNotifications", true))
        {
            if (!launch.ContactCollectionApproved)
                throw new InvalidOperationException("Contact storage requires approval.");
            return;
        }

        if (configuration.GetValue<bool>("Contact:SubmissionsEnabled"))
        {
            var email = new EmailAddressAttribute();
            if (!launch.ContactCollectionApproved
                || string.IsNullOrWhiteSpace(configuration["Resend:ApiKey"])
                || string.IsNullOrWhiteSpace(configuration["Resend:FromEmail"])
                || !email.IsValid(configuration["Resend:FromEmail"])
                || string.IsNullOrWhiteSpace(configuration["Resend:NotificationEmail"])
                || !email.IsValid(configuration["Resend:NotificationEmail"]))
                throw new InvalidOperationException("Public contact collection requires approval and configured email delivery.");
        }
    }

    public static bool IsPublicPage(PathString path)
    {
        var normalized = path.Value?.TrimEnd('/') is { Length: > 0 } value ? value : "/";
        return NavigationCatalog.PublicSitemapPaths.Contains(normalized, StringComparer.OrdinalIgnoreCase)
            || normalized.Equals("/privacy", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPublicAsset(PathString path) =>
        path.StartsWithSegments("/css") || path.StartsWithSegments("/js")
        || path.StartsWithSegments("/images") || path.StartsWithSegments("/fonts");
}
