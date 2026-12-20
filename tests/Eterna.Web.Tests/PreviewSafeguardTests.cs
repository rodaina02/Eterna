using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Eterna.Web.Tests;

public sealed class PreviewSafeguardTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/ABOUT")]
    [InlineData("/health/live")]
    [InlineData("/robots.txt")]
    [InlineData("/css/tokens.css")]
    public async Task Preview_requires_credentials_before_routes_and_static_files(string path)
    {
        await using var factory = new ContactWebApplicationFactory { PreviewEnabled = true };
        using var client = HttpsClient(factory);

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("noindex, nofollow, noarchive", response.Headers.GetValues("X-Robots-Tag").Single());
        Assert.Contains("Basic", response.Headers.WwwAuthenticate.ToString());
    }

    [Fact]
    public async Task Valid_preview_credentials_allow_pages_and_assets_but_invalid_credentials_do_not()
    {
        await using var factory = new ContactWebApplicationFactory { PreviewEnabled = true };
        using var client = HttpsClient(factory);
        client.DefaultRequestHeaders.Authorization = Basic("preview-test-user", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/")).StatusCode);

        client.DefaultRequestHeaders.Authorization = Basic("preview-test-user", "preview-test-password");
        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        Assert.Equal("noindex, nofollow, noarchive", home.Headers.GetValues("X-Robots-Tag").Single());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/robots.txt")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/css/tokens.css")).StatusCode);
    }

    [Fact]
    public void Production_preview_fails_startup_without_credentials()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("PreviewAccess:Enabled", "true");
        });

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("Preview access is enabled", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Preview_rejects_plain_http_even_with_credentials()
    {
        await using var factory = new ContactWebApplicationFactory { PreviewEnabled = true };
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.BaseAddress = new Uri("http://localhost");
        client.DefaultRequestHeaders.Authorization = Basic("preview-test-user", "preview-test-password");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/")).StatusCode);
    }

    [Fact]
    public async Task Disabled_contact_post_returns_503_with_valid_antiforgery_and_no_form_is_shown()
    {
        await using var factory = new ContactWebApplicationFactory { SubmissionsEnabled = false };
        using var client = HttpsClient(factory);
        var get = await client.GetAsync("/contact");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Contains("Contact submissions are unavailable", await get.Content.ReadAsStringAsync());
        Assert.DoesNotContain("<form", await get.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var context = new DefaultHttpContext { RequestServices = factory.Services };
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("localhost");
        var token = factory.Services.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context).RequestToken!;
        var cookie = context.Response.Headers.SetCookie.ToString().Split(';', 2)[0];
        using var request = new HttpRequestMessage(HttpMethod.Post, "/contact")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Name"] = "Synthetic User",
                ["Email"] = "synthetic@example.invalid",
                ["Service"] = "Website",
                ["Message"] = "Synthetic request"
            })
        };
        request.Headers.Add("Cookie", cookie);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(request)).StatusCode);
    }

    private static HttpClient HttpsClient(ContactWebApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.BaseAddress = new Uri("https://localhost");
        return client;
    }

    private static AuthenticationHeaderValue Basic(string username, string password) =>
        new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
}
