using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Eterna.Web.Hosting;

public sealed class PreviewAccessOptions
{
    public const string SectionName = "PreviewAccess";
    public const string Scheme = "PreviewBasic";

    public bool Enabled { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public static class PreviewAccessExtensions
{
    public static IServiceCollection AddEternaPreviewAccess(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var settings = configuration.GetSection(PreviewAccessOptions.SectionName)
            .Get<PreviewAccessOptions>() ?? new PreviewAccessOptions();

        if (settings.Enabled && (string.IsNullOrWhiteSpace(settings.Username)
            || string.IsNullOrWhiteSpace(settings.Password)))
        {
            throw new InvalidOperationException(
                "Preview access is enabled but its credentials are missing.");
        }

        services.Configure<PreviewAccessOptions>(configuration.GetSection(PreviewAccessOptions.SectionName));
        services.AddAuthentication(PreviewAccessOptions.Scheme)
            .AddScheme<AuthenticationSchemeOptions, PreviewBasicHandler>(
                PreviewAccessOptions.Scheme, _ => { });
        return services;
    }

    public static IApplicationBuilder UseEternaPreviewAccess(this IApplicationBuilder app)
    {
        app.UseAuthentication();
        return app.Use(async (context, next) =>
        {
            var settings = context.RequestServices.GetRequiredService<IOptions<PreviewAccessOptions>>().Value;
            var launch = context.RequestServices.GetRequiredService<IOptions<PublicLaunchOptions>>().Value;
            if (launch.AnonymousEnabled)
            {
                var path = context.Request.Path;
                var publicPage = PublicLaunchOptions.IsPublicPage(path);
                var publicAsset = PublicLaunchOptions.IsPublicAsset(path);
                var publicUtility = path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)
                    || path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase)
                    || path.Equals("/Error", StringComparison.OrdinalIgnoreCase)
                    || path.Equals("/StatusCode", StringComparison.OrdinalIgnoreCase);
                var read = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);
                var contactPost = HttpMethods.IsPost(context.Request.Method)
                    && string.Equals(path.Value?.TrimEnd('/'), "/contact", StringComparison.OrdinalIgnoreCase);
                if ((read && (publicPage || publicAsset || publicUtility)) || contactPost
                    || (HttpMethods.IsPost(context.Request.Method) && (path == "/Error" || path == "/StatusCode")))
                {
                    if (!context.Request.IsHttps)
                    {
                        var origin = context.RequestServices.GetRequiredService<IConfiguration>()["Site:CanonicalBaseUrl"]!.TrimEnd('/');
                        context.Response.Redirect(origin + context.Request.PathBase + path + context.Request.QueryString, permanent: true, preserveMethod: true);
                        return;
                    }
                    if (launch.EvaluationEnabled || string.Equals(path.Value?.TrimEnd('/'), "/contact", StringComparison.OrdinalIgnoreCase))
                        context.Response.Headers.CacheControl = "no-store";
                    context.Response.OnStarting(() =>
                    {
                        if (launch.EvaluationEnabled || !publicPage || context.Response.StatusCode >= 400)
                            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
                        return Task.CompletedTask;
                    });
                    await next();
                    return;
                }
                // Fail closed for unlisted routes; only known operational routes
                // use the credential challenge. Unknown URLs receive a branded 404.
                if (!path.StartsWithSegments("/health") && !path.StartsWithSegments("/design-system"))
                {
                    context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
                    context.Response.Headers.CacheControl = "no-store";
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    if (read)
                    {
                        context.Request.Path = "/StatusCode";
                        context.Request.QueryString = new QueryString("?code=404");
                        await next();
                    }
                    return;
                }
            }
            if (!settings.Enabled)
            {
                await next();
                return;
            }

            context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow, noarchive";
            context.Response.Headers.CacheControl = "no-store";

            // Do not accept a reusable Basic credential over plaintext HTTP.
            if (!context.Request.IsHttps)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            if (context.User.Identity?.IsAuthenticated != true)
            {
                await context.ChallengeAsync(PreviewAccessOptions.Scheme);
                return;
            }

            await next();
        });
    }
}

internal sealed class PreviewBasicHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly PreviewAccessOptions _settings;

    public PreviewBasicHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IOptions<PreviewAccessOptions> settings)
        : base(options, logger, encoder)
    {
        _settings = settings.Value;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header[6..].Trim()));
            var separator = decoded.IndexOf(':');
            if (separator < 0)
            {
                return Task.FromResult(AuthenticateResult.Fail("Invalid preview credential."));
            }

            var username = Encoding.UTF8.GetBytes(decoded[..separator]);
            var password = Encoding.UTF8.GetBytes(decoded[(separator + 1)..]);
            var expectedUsername = Encoding.UTF8.GetBytes(_settings.Username);
            var expectedPassword = Encoding.UTF8.GetBytes(_settings.Password);
            if (FixedEquals(username, expectedUsername) && FixedEquals(password, expectedPassword))
            {
                var principal = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.Name, _settings.Username)], Scheme.Name));
                return Task.FromResult(AuthenticateResult.Success(
                    new AuthenticationTicket(principal, Scheme.Name)));
            }
        }
        catch (FormatException)
        {
            // Malformed credentials receive the same challenge as incorrect credentials.
        }

        return Task.FromResult(AuthenticateResult.Fail("Invalid preview credential."));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Basic realm=\"Eterna Preview\", charset=\"UTF-8\"";
        return Task.CompletedTask;
    }

    private static bool FixedEquals(byte[] actual, byte[] expected) =>
        actual.Length == expected.Length && CryptographicOperations.FixedTimeEquals(actual, expected);
}
