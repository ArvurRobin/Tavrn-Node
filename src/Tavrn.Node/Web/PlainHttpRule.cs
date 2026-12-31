using System.Net;
using Microsoft.AspNetCore.Http;

namespace Tavrn.Node.Web;

/// <summary>
/// Decides who may set up the Node and log in without HTTPS: only people on the same machine, in the home network or
/// in a VPN. Passwords sent over the internet without HTTPS could be read by others on the way.
/// </summary>
internal sealed class PlainHttpRule
{
    private static readonly IPNetwork[] s_homeNetworks =
    [
        // The same machine.
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("::1/128"),
        // Private addresses, which routers never pass on to the internet.
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("fc00::/7"),
        // Addresses that devices give themselves inside one network.
        IPNetwork.Parse("169.254.0.0/16"),
        IPNetwork.Parse("fe80::/10"),
    ];

    // A program that passes on requests, a proxy, adds one of these. The sender then seems to be the proxy.
    private static readonly string[] s_proxyHeaders = ["Forwarded", "X-Forwarded-For", "X-Real-IP", "Via"];

    private readonly IPNetwork[] _allowedNetworks;

    /// <param name="vpnNetworks">Further networks that the Node Admin trusts.</param>
    public PlainHttpRule(IEnumerable<IPNetwork> vpnNetworks)
    {
        _allowedNetworks = [.. s_homeNetworks, .. vpnNetworks];
    }

    /// <summary>Tells whether this request may contain passwords and codes.</summary>
    public bool Allows(HttpContext context)
    {
        return context.Request.IsHttps
            || (!IsFromProxy(context.Request) && IsNearby(context.Connection.RemoteIpAddress));
    }

    /// <summary>Lets only allowed requests through. Browsers and proxies never keep the answers.</summary>
    /// <param name="answer">Answers the allowed ones.</param>
    /// <param name="refuse">Tells all others that they need HTTPS.</param>
    public RequestDelegate Guard(RequestDelegate answer, RequestDelegate refuse)
    {
        return context =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Allows(context) ? answer(context) : refuse(context);
        };
    }

    private bool IsNearby(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        // The Node listens for both kinds of addresses at once, and then sees IPv4 ones wrapped into IPv6.
        IPAddress actual = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return Array.Exists(_allowedNetworks, network => network.Contains(actual));
    }

    private static bool IsFromProxy(HttpRequest request)
    {
        return Array.Exists(s_proxyHeaders, request.Headers.ContainsKey);
    }
}
