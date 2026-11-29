using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace Eterna.Web.Hosting;

public sealed class ReverseProxyOptions
{
    public const string SectionName = "ReverseProxy";

    public int ForwardLimit { get; set; } = 1;
    public string[] KnownProxies { get; set; } = [];
    public string[] KnownNetworks { get; set; } = [];
}

public static class ReverseProxyExtensions
{
    public static IServiceCollection AddEternaForwardedHeaders(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var proxyOptions = configuration
            .GetSection(ReverseProxyOptions.SectionName)
            .Get<ReverseProxyOptions>() ?? new ReverseProxyOptions();

        if (proxyOptions.ForwardLimit < 1)
        {
            throw new InvalidOperationException(
                "ReverseProxy:ForwardLimit must be at least 1.");
        }

        var parsedProxies = new List<IPAddress>();
        foreach (var entry in proxyOptions.KnownProxies ?? [])
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                continue;
            }

            if (!IPAddress.TryParse(entry.Trim(), out var ipAddress))
            {
                throw new InvalidOperationException(
                    $"ReverseProxy:KnownProxies contains an invalid IP address: '{entry}'.");
            }

            parsedProxies.Add(NormalizeIpAddress(ipAddress));
        }

        var parsedNetworks = new List<System.Net.IPNetwork>();
        foreach (var entry in proxyOptions.KnownNetworks ?? [])
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                continue;
            }

            if (!System.Net.IPNetwork.TryParse(entry.Trim(), out var network))
            {
                throw new InvalidOperationException(
                    $"ReverseProxy:KnownNetworks contains an invalid CIDR network: '{entry}'.");
            }

            parsedNetworks.Add(network);
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = proxyOptions.ForwardLimit;

            // Keep ASP.NET Core's restrictive loopback defaults unless explicit proxies/networks are configured.
            foreach (var proxy in parsedProxies)
            {
                options.KnownProxies.Add(proxy);
            }

            foreach (var network in parsedNetworks)
            {
                options.KnownIPNetworks.Add(network);
            }
        });

        return services;
    }

    internal static IPAddress NormalizeIpAddress(IPAddress address)
    {
        return address.IsIPv4MappedToIPv6
            ? address.MapToIPv4()
            : address;
    }
}
