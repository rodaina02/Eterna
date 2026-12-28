namespace Eterna.Application.Options;

public sealed class ContactOptions
{
    public const string SectionName = "Contact";

    /// <summary>Contact intake is opt-in, including in private previews.</summary>
    public bool SubmissionsEnabled { get; set; }

    /// <summary>Send email after successful storage when enabled.</summary>
    public bool SendNotifications { get; set; } = true;

    /// <summary>
    /// Server-side secret used to hash client IP addresses before persistence.
    /// Set via user secrets or environment variable <c>Contact__IpHashSecret</c>.
    /// </summary>
    public string IpHashSecret { get; set; } = string.Empty;
}
