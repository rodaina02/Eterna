using System.Net;
using System.Text.RegularExpressions;
using Eterna.Application.Abstractions;
using Eterna.Application.Contacts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Eterna.Web.Tests;

public sealed class HostingCompatibilityTests
{
    [Fact]
    public async Task Untrusted_proxy_forwarded_headers_are_ignored_in_production()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("203.0.113.50")
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Host = "eterna.code.run";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.77");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Contains("Sitemap: http://eterna.code.run/sitemap.xml", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Sitemap: https://", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trusted_proxy_ip_forwarded_https_and_hsts_are_recognized()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Host = "eterna.code.run";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.77");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Contains("Sitemap: https://eterna.code.run/sitemap.xml", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trusted_proxy_network_cidr_is_recognized()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.42.0.19"),
            KnownNetworks = ["10.42.0.0/16"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Host = "eterna.code.run";
        request.Headers.Add("X-Forwarded-Proto", "https");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Contains("Sitemap: https://eterna.code.run/sitemap.xml", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ipv4_mapped_ipv6_proxy_peer_matches_ipv4_known_proxy()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5").MapToIPv6(),
            KnownProxies = ["10.20.0.5"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Host = "eterna.code.run";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.77");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Contains("Sitemap: https://eterna.code.run/sitemap.xml", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ipv4_mapped_ipv6_proxy_peer_matches_ipv4_known_network()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.42.0.19").MapToIPv6(),
            KnownNetworks = ["10.42.0.0/16"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/robots.txt");
        request.Headers.Host = "eterna.code.run";
        request.Headers.Add("X-Forwarded-Proto", "https");
        request.Headers.Add("X-Forwarded-For", "198.51.100.77");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Strict-Transport-Security"));
        Assert.Contains("Sitemap: https://eterna.code.run/sitemap.xml", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ipv4_and_ipv4_mapped_ipv6_share_rate_limit_partition()
    {
        var remoteIps = new Queue<IPAddress>(
        [
            IPAddress.Parse("10.20.0.5"),
            IPAddress.Parse("::ffff:10.20.0.5"),
            IPAddress.Parse("10.20.0.5"),
            IPAddress.Parse("10.20.0.6")
        ]);

        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddressProvider = () => remoteIps.Dequeue(),
            GlobalPermitLimit = 2
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/about")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/about")).StatusCode);

        var limitedResponse = await client.GetAsync("/about");
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);

        // A distinct IPv4 client still receives its own bucket.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/about")).StatusCode);
    }

    [Fact]
    public async Task Trusted_proxy_uses_forwarded_client_ip_and_ignores_leftmost_spoofed_ip()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"],
            ForwardLimit = 1,
            GlobalPermitLimit = 2
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        for (var i = 0; i < 2; i++)
        {
            using var okRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
            okRequest.Headers.Add("X-Forwarded-For", "198.51.100.10");
            var okResponse = await client.SendAsync(okRequest);
            Assert.Equal(HttpStatusCode.OK, okResponse.StatusCode);
        }

        // Spoofing a different leftmost IP must not bypass the rightmost edge-appended client IP.
        using var spoofedRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
        spoofedRequest.Headers.Add("X-Forwarded-For", "192.0.2.99, 198.51.100.10");
        var limitedResponse = await client.SendAsync(spoofedRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);

        // A genuinely different client behind the same trusted proxy gets its own rate-limit bucket.
        using var otherClientRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
        otherClientRequest.Headers.Add("X-Forwarded-For", "198.51.100.20");
        var otherClientResponse = await client.SendAsync(otherClientRequest);
        Assert.Equal(HttpStatusCode.OK, otherClientResponse.StatusCode);
    }

    [Fact]
    public async Task Untrusted_proxy_cannot_spoof_client_ip_to_bypass_rate_limiting()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("203.0.113.50"),
            GlobalPermitLimit = 2
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        foreach (var spoofedIp in new[] { "198.51.100.1", "198.51.100.2" })
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/about");
            req.Headers.Add("X-Forwarded-For", spoofedIp);
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        using var third = new HttpRequestMessage(HttpMethod.Get, "/about");
        third.Headers.Add("X-Forwarded-For", "198.51.100.3");
        var thirdResponse = await client.SendAsync(third);
        Assert.Equal(HttpStatusCode.TooManyRequests, thirdResponse.StatusCode);
    }

    [Fact]
    public async Task Global_rate_limit_429_renders_custom_status_code_page_without_secondary_rejection()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"],
            GlobalPermitLimit = 2
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        // A 404 re-executes /StatusCode; it must only consume 1 global permit, not 2.
        using var notFoundRequest = new HttpRequestMessage(HttpMethod.Get, "/does-not-exist-rate-limit-check");
        notFoundRequest.Headers.Add("X-Forwarded-For", "198.51.100.55");
        var notFoundResponse = await client.SendAsync(notFoundRequest);
        Assert.Equal(HttpStatusCode.NotFound, notFoundResponse.StatusCode);

        // Second permit is still available because /StatusCode did not consume a second permit.
        using var secondRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
        secondRequest.Headers.Add("X-Forwarded-For", "198.51.100.55");
        var secondResponse = await client.SendAsync(secondRequest);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

        // Third request exhausts GlobalPermitLimit=2 and must render the custom 429 HTML page.
        using var limitedRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
        limitedRequest.Headers.Add("X-Forwarded-For", "198.51.100.55");
        var limitedResponse = await client.SendAsync(limitedRequest);
        var limitedBody = await limitedResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
        Assert.Contains("Please pause.", limitedBody, StringComparison.Ordinal);
        Assert.Contains("Too many requests were received. Try again shortly.", limitedBody, StringComparison.Ordinal);

        // Normal endpoints remain subject to the global limiter for other clients too.
        using var otherClientRequest = new HttpRequestMessage(HttpMethod.Get, "/about");
        otherClientRequest.Headers.Add("X-Forwarded-For", "198.51.100.56");
        var otherClientResponse = await client.SendAsync(otherClientRequest);
        Assert.Equal(HttpStatusCode.OK, otherClientResponse.StatusCode);
    }

    [Fact]
    public async Task Production_health_endpoint_returns_ok_without_redirect_over_internal_http()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Loopback
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Production_contact_fails_closed_when_proxy_is_untrusted()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("203.0.113.50")
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        foreach (var path in new[] { "/", "/contact" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "eterna.code.run";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "198.51.100.88");

            var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();

            // The homepage no longer issues a form token. In this legacy fixture
            // preview/public-launch are both disabled, while contact still requires
            // a secure transport to generate its antiforgery token.
            if (path == "/")
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.DoesNotContain("name=\"__RequestVerificationToken\"", body, StringComparison.Ordinal);
                Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
                    && cookies.Any(cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)));
                continue;
            }
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Contains("Something went wrong.", body, StringComparison.Ordinal);
            Assert.DoesNotContain("InvalidOperationException", body, StringComparison.Ordinal);
            Assert.DoesNotContain("CheckSSLConfig", body, StringComparison.Ordinal);
            Assert.DoesNotContain("ConnectionStrings", body, StringComparison.Ordinal);
            Assert.DoesNotContain("ApiKey", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Production_homepage_and_contact_succeed_with_secure_antiforgery_cookie_when_proxy_is_trusted()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });

        foreach (var path in new[] { "/", "/contact" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Host = "eterna.code.run";
            request.Headers.Add("X-Forwarded-Proto", "https");
            request.Headers.Add("X-Forwarded-For", "198.51.100.89");

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            if (path == "/")
            {
                Assert.DoesNotContain("name=\"__RequestVerificationToken\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
                Assert.False(response.Headers.TryGetValues("Set-Cookie", out var cookies)
                    && cookies.Any(cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal)));
                continue;
            }

            var setCookies = response.Headers.GetValues("Set-Cookie").ToList();
            var antiforgeryCookie = Assert.Single(
                setCookies,
                cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));

            Assert.Contains("secure", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Production_antiforgery_and_tempdata_cookies_are_secure_and_httponly()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"],
            ContactPermitLimit = 1
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });

        using var getRequest = new HttpRequestMessage(HttpMethod.Get, "/contact");
        getRequest.Headers.Add("X-Forwarded-Proto", "https");
        getRequest.Headers.Add("X-Forwarded-For", "198.51.100.30");

        var getResponse = await client.SendAsync(getRequest);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var antiforgerySetCookies = getResponse.Headers.GetValues("Set-Cookie").ToList();
        var antiforgeryCookie = Assert.Single(
            antiforgerySetCookies,
            cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));

        Assert.Contains("httponly", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", antiforgeryCookie, StringComparison.OrdinalIgnoreCase);

        var html = await getResponse.Content.ReadAsStringAsync();
        var token = ExtractAntiforgery(html);
        var cookieHeader = antiforgeryCookie.Split(';', 2)[0];

        HttpResponseMessage? rateLimitedResponse = null;
        for (var i = 0; i < 2; i++)
        {
            using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/contact")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Name"] = "Amira Hassan",
                    ["Email"] = "amira@example.com",
                    ["Service"] = "Website",
                    ["Message"] = "A durable storefront."
                })
            };
            postRequest.Headers.Add("X-Forwarded-Proto", "https");
            postRequest.Headers.Add("X-Forwarded-For", "198.51.100.30");
            postRequest.Headers.Add("Cookie", cookieHeader);

            rateLimitedResponse = await client.SendAsync(postRequest);
        }

        Assert.NotNull(rateLimitedResponse);
        Assert.Equal(HttpStatusCode.Redirect, rateLimitedResponse!.StatusCode);

        var tempDataCookies = rateLimitedResponse.Headers.GetValues("Set-Cookie").ToList();
        var tempDataCookie = Assert.Single(
            tempDataCookies,
            cookie => cookie.StartsWith(".AspNetCore.Mvc.CookieTempDataProvider=", StringComparison.Ordinal));

        Assert.Contains("httponly", tempDataCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", tempDataCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", tempDataCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Post_error_and_status_code_paths_render_sanitized_html_without_405()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"]
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var missingTokenRequest = new HttpRequestMessage(HttpMethod.Post, "/contact")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Name"] = "Amira Hassan",
                ["Email"] = "amira@example.com",
                ["Service"] = "Website",
                ["Message"] = "A durable storefront."
            })
        };
        missingTokenRequest.Headers.Add("X-Forwarded-Proto", "https");
        missingTokenRequest.Headers.Add("X-Forwarded-For", "198.51.100.40");

        var missingTokenResponse = await client.SendAsync(missingTokenRequest);

        var missingTokenBody = await missingTokenResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, missingTokenResponse.StatusCode);
        Assert.Contains("Something went wrong.", missingTokenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", missingTokenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("ConnectionStrings", missingTokenBody, StringComparison.Ordinal);
        Assert.DoesNotContain("ApiKey", missingTokenBody, StringComparison.Ordinal);

        var postErrorResponse = await client.PostAsync("/Error", new FormUrlEncodedContent([]));
        var postErrorBody = await postErrorResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, postErrorResponse.StatusCode);
        Assert.Contains("Something went wrong.", postErrorBody, StringComparison.Ordinal);

        var postStatusResponse = await client.PostAsync("/StatusCode?code=400", new FormUrlEncodedContent([]));
        var postStatusBody = await postStatusResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, postStatusResponse.StatusCode);
        Assert.Contains("Something went wrong.", postStatusBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unhandled_exception_during_post_renders_sanitized_500_via_exception_handler()
    {
        await using var factory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"],
            ConfigureTestServices = services =>
            {
                services.RemoveAll<IContactSubmissionService>();
                services.AddScoped<IContactSubmissionService, ThrowingContactSubmissionService>();
            }
        };

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });

        using var getRequest = new HttpRequestMessage(HttpMethod.Get, "/contact");
        getRequest.Headers.Add("X-Forwarded-Proto", "https");
        getRequest.Headers.Add("X-Forwarded-For", "198.51.100.91");

        var getResponse = await client.SendAsync(getRequest);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var html = await getResponse.Content.ReadAsStringAsync();
        var token = ExtractAntiforgery(html);
        var antiforgeryCookie = Assert.Single(
            getResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
        var cookieHeader = antiforgeryCookie.Split(';', 2)[0];

        using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/contact")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Name"] = "Amira Hassan",
                ["Email"] = "amira@example.com",
                ["Service"] = "Website",
                ["Message"] = "Trigger unhandled POST exception."
            })
        };
        postRequest.Headers.Add("X-Forwarded-Proto", "https");
        postRequest.Headers.Add("X-Forwarded-For", "198.51.100.91");
        postRequest.Headers.Add("Cookie", cookieHeader);

        var postResponse = await client.SendAsync(postRequest);
        var postBody = await postResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, postResponse.StatusCode);
        Assert.Contains("Something went wrong.", postBody, StringComparison.Ordinal);
        Assert.DoesNotContain("Simulated sensitive database failure", postBody, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-password", postBody, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", postBody, StringComparison.Ordinal);
        Assert.DoesNotContain("ThrowingContactSubmissionService", postBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Design_system_is_available_in_development_and_unroutable_outside_development()
    {
        await using var devFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Development",
            RemoteIpAddress = IPAddress.Loopback
        };
        var devClient = devFactory.CreateClient();
        var devResponse = await devClient.GetAsync("/design-system");
        Assert.Equal(HttpStatusCode.OK, devResponse.StatusCode);

        await using var prodFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            RemoteIpAddress = IPAddress.Parse("10.20.0.5"),
            KnownProxies = ["10.20.0.5"]
        };
        var prodClient = prodFactory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });

        var prodGet = await prodClient.GetAsync("/design-system");
        var prodGetBody = await prodGet.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.NotFound, prodGet.StatusCode);
        Assert.Contains("Page not found.", prodGetBody, StringComparison.Ordinal);

        var prodPascalCase = await prodClient.GetAsync("/DesignSystem");
        Assert.Equal(HttpStatusCode.NotFound, prodPascalCase.StatusCode);

        using var prodHeadRequest = new HttpRequestMessage(HttpMethod.Head, "/design-system");
        var prodHead = await prodClient.SendAsync(prodHeadRequest);
        Assert.Equal(HttpStatusCode.NotFound, prodHead.StatusCode);

        using var prodPostWithoutToken = new HttpRequestMessage(HttpMethod.Post, "/design-system")
        {
            Content = new FormUrlEncodedContent([])
        };
        var prodPostWithoutTokenResponse = await prodClient.SendAsync(prodPostWithoutToken);
        Assert.Equal(HttpStatusCode.NotFound, prodPostWithoutTokenResponse.StatusCode);

        // Harvest a valid antiforgery cookie + token from the canonical intake.
        using var homeGet = new HttpRequestMessage(HttpMethod.Get, "/contact");
        homeGet.Headers.Add("X-Forwarded-Proto", "https");
        homeGet.Headers.Add("X-Forwarded-For", "198.51.100.70");
        var homeResponse = await prodClient.SendAsync(homeGet);
        Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);

        var homeHtml = await homeResponse.Content.ReadAsStringAsync();
        var token = ExtractAntiforgery(homeHtml);
        var antiforgeryCookie = Assert.Single(
            homeResponse.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
        var cookieHeader = antiforgeryCookie.Split(';', 2)[0];

        using var prodPostWithValidToken = new HttpRequestMessage(HttpMethod.Post, "/design-system")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            })
        };
        prodPostWithValidToken.Headers.Add("X-Forwarded-Proto", "https");
        prodPostWithValidToken.Headers.Add("X-Forwarded-For", "198.51.100.70");
        prodPostWithValidToken.Headers.Add("Cookie", cookieHeader);

        var prodPostWithValidTokenResponse = await prodClient.SendAsync(prodPostWithValidToken);
        Assert.Equal(HttpStatusCode.NotFound, prodPostWithValidTokenResponse.StatusCode);

        await using var stagingFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Staging",
            RemoteIpAddress = IPAddress.Loopback
        };
        var stagingClient = stagingFactory.CreateClient();
        var stagingGet = await stagingClient.GetAsync("/design-system");
        Assert.Equal(HttpStatusCode.NotFound, stagingGet.StatusCode);
    }

    [Fact]
    public async Task Invalid_reverse_proxy_configuration_fails_fast_on_startup()
    {
        await using var zeroLimitFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            ForwardLimit = 0
        };
        Assert.Throws<InvalidOperationException>(() => zeroLimitFactory.CreateClient());

        await using var invalidProxyFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            KnownProxies = ["not-an-ip"]
        };
        Assert.Throws<InvalidOperationException>(() => invalidProxyFactory.CreateClient());

        await using var invalidNetworkFactory = new HostingWebApplicationFactory
        {
            EnvironmentName = "Production",
            KnownNetworks = ["10.42.0.0/99"]
        };
        Assert.Throws<InvalidOperationException>(() => invalidNetworkFactory.CreateClient());
    }

    private static string ExtractAntiforgery(string html)
    {
        var match = Regex.Match(
            html,
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
            RegexOptions.IgnoreCase);

        if (!match.Success)
        {
            match = Regex.Match(
                html,
                "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"",
                RegexOptions.IgnoreCase);
        }

        Assert.True(match.Success, "Antiforgery token was not emitted.");
        return match.Groups[1].Value;
    }

    private sealed class ThrowingContactSubmissionService : IContactSubmissionService
    {
        public Task<ContactSubmitResult> SubmitAsync(
            ContactFormRequest request,
            ContactSubmitContext context,
            CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException(
                "Simulated sensitive database failure: Password=super-secret-password");
        }
    }

    private sealed class HostingWebApplicationFactory : WebApplicationFactory<Program>
    {
        private static readonly (string Base64, string Password) TestCertificate =
            TestCertificateFactory.CreateRsaPfx("CN=Eterna-HostingTests");

        private readonly InMemoryXmlRepository _xmlRepository = new();

        public string EnvironmentName { get; init; } = "Production";
        public IPAddress? RemoteIpAddress { get; init; }
        public Func<IPAddress>? RemoteIpAddressProvider { get; init; }
        public int ForwardLimit { get; init; } = 1;
        public string[] KnownProxies { get; init; } = [];
        public string[] KnownNetworks { get; init; } = [];
        public int GlobalPermitLimit { get; init; } = 1000;
        public int ContactPermitLimit { get; init; } = 100;
        public Action<IServiceCollection>? ConfigureTestServices { get; init; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(EnvironmentName);

            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=db.eterna.test.invalid;Port=5432;Database=eterna_test;Username=eterna_app;Password=test-only;SSL Mode=Require;Pooling=true;Maximum Pool Size=5;Minimum Pool Size=0;Timeout=2;Command Timeout=2",
                ["Database:AutoInitializeInDevelopment"] = "false",
                ["DataProtection:ApplicationName"] = "Eterna.Web",
                ["Contact:IpHashSecret"] = "hosting-test-secret",
                ["PreviewAccess:Enabled"] = "false",
                ["Contact:SubmissionsEnabled"] = "true",
                ["Resend:ApiKey"] = "",
                ["Site:CanonicalBaseUrl"] = "",
                ["RateLimiting:ContactPermitLimit"] = ContactPermitLimit.ToString(),
                ["RateLimiting:ContactWindowMinutes"] = "10",
                ["RateLimiting:GlobalPermitLimit"] = GlobalPermitLimit.ToString(),
                ["RateLimiting:GlobalWindowMinutes"] = "1",
                ["ReverseProxy:ForwardLimit"] = ForwardLimit.ToString()
            };

            if (!string.Equals(EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase))
            {
                settings["DataProtection:CertificateBase64"] = TestCertificate.Base64;
                settings["DataProtection:CertificatePassword"] = TestCertificate.Password;
            }

            for (var i = 0; i < KnownProxies.Length; i++)
            {
                settings[$"ReverseProxy:KnownProxies:{i}"] = KnownProxies[i];
            }

            for (var i = 0; i < KnownNetworks.Length; i++)
            {
                settings[$"ReverseProxy:KnownNetworks:{i}"] = KnownNetworks[i];
            }

            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(settings);
            });

            builder.ConfigureServices(services =>
            {
                if (!string.Equals(EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase))
                {
                    services.Configure<KeyManagementOptions>(options =>
                    {
                        options.XmlRepository = _xmlRepository;
                    });
                }

                if (RemoteIpAddressProvider is not null)
                {
                    services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(RemoteIpAddressProvider));
                }
                else if (RemoteIpAddress is not null)
                {
                    services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(() => RemoteIpAddress));
                }

                ConfigureTestServices?.Invoke(services);
            });
        }
    }

    private sealed class RemoteIpStartupFilter(Func<IPAddress> remoteIpProvider) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use(async (context, nextMiddleware) =>
                {
                    context.Connection.RemoteIpAddress = remoteIpProvider();
                    await nextMiddleware();
                });

                next(app);
            };
        }
    }
}
