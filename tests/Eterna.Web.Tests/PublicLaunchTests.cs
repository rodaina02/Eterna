using System.Net;
using Eterna.Web.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Eterna.Web.Tests;

public sealed class PublicLaunchTests
{
    private static Dictionary<string, string?> Settings() => new()
    {
        ["PublicLaunch:Enabled"] = "true",
        ["PublicLaunch:ApprovedPrivacyNotice"] = "Synthetic test notice, not for publication.",
        ["PreviewAccess:Enabled"] = "true",
        ["PreviewAccess:Username"] = "test-operator",
        ["PreviewAccess:Password"] = "synthetic-test-value",
        ["Site:CanonicalBaseUrl"] = "https://example.invalid",
        ["Contact:SubmissionsEnabled"] = "false"
    };

    [Theory]
    [InlineData("PublicLaunch:ApprovedPrivacyNotice", "")]
    [InlineData("PreviewAccess:Enabled", "false")]
    [InlineData("Site:CanonicalBaseUrl", "http://example.invalid")]
    [InlineData("Contact:SubmissionsEnabled", "true")]
    public void Missing_release_requirements_fail_startup(string key, string value)
    {
        var settings = Settings();
        settings[key] = value;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(settings);
        Assert.Throws<InvalidOperationException>(() => PublicLaunchOptions.Validate(builder.Configuration, builder.Environment));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Public_mode_allows_only_approved_pages_and_protects_operations(bool evaluation)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.WebHost.UseTestServer();
        var settings = Settings();
        if (evaluation)
        {
            settings["PublicLaunch:Enabled"] = "false";
            settings["PublicLaunch:EvaluationEnabled"] = "true";
            settings["PublicLaunch:ApprovedPrivacyNotice"] = "";
        }
        builder.Configuration.AddInMemoryCollection(settings);
        PublicLaunchOptions.Validate(builder.Configuration, builder.Environment);
        builder.Services.Configure<PublicLaunchOptions>(builder.Configuration.GetSection("PublicLaunch"));
        builder.Services.AddEternaPreviewAccess(builder.Configuration);
        await using var app = builder.Build();
        app.UseEternaPreviewAccess();
        app.Run(context => context.Response.WriteAsync("synthetic endpoint"));
        await app.StartAsync();
        var client = app.GetTestClient();
        client.BaseAddress = new Uri("https://example.invalid");
        foreach (var path in new[] { "/", "/work", "/services", "/about", "/technologies", "/industries", "/contact", "/privacy", "/robots.txt", "/sitemap.xml", "/css/site.css" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty(response.Headers.WwwAuthenticate);
            if (evaluation)
                Assert.Contains("noindex", response.Headers.GetValues("X-Robots-Tag").Single());
        }
        foreach (var path in new[] { "/health", "/health/live", "/health/ready", "/design-system" })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.NotEmpty(response.Headers.WwwAuthenticate);
        }
        var missing = await client.GetAsync("/unknown");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("noindex", missing.Headers.GetValues("X-Robots-Tag").Single());
        var http = await client.GetAsync("http://example.invalid/contact");
        Assert.Equal(HttpStatusCode.PermanentRedirect, http.StatusCode);
        Assert.Equal("https://example.invalid/contact", http.Headers.Location!.AbsoluteUri);
    }

    [Theory]
    [InlineData("PublicLaunch:Enabled", "true")]
    [InlineData("PublicLaunch:ContactCollectionApproved", "true")]
    [InlineData("Contact:SubmissionsEnabled", "true")]
    [InlineData("PreviewAccess:Enabled", "false")]
    public void Evaluation_rejects_real_collection_and_unprotected_operations(string key, string value)
    {
        var settings = Settings();
        settings["PublicLaunch:Enabled"] = "false";
        settings["PublicLaunch:EvaluationEnabled"] = "true";
        settings[key] = value;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Production });
        builder.Configuration.AddInMemoryCollection(settings);
        Assert.Throws<InvalidOperationException>(() => PublicLaunchOptions.Validate(builder.Configuration, builder.Environment));
    }
}
