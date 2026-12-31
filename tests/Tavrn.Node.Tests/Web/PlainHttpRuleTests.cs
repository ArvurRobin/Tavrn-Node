using System.Net;
using Microsoft.AspNetCore.Http;
using Tavrn.Node.Web;
using Xunit;

namespace Tavrn.Node.Tests.Web;

public sealed class PlainHttpRuleTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("::ffff:192.168.178.20")]
    [InlineData("169.254.1.1")]
    [InlineData("fd12:3456::1")]
    [InlineData("fe80::1")]
    [InlineData("100.64.1.2")]
    public void Allows_NearbyAddressesAndTheNamedVpn(string address)
    {
        Assert.True(IsAllowed(address));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("100.128.0.1")]
    [InlineData("2a01:4f8::1")]
    public void Allows_AddressesFromTheInternet_OnlyWithHttps(string address)
    {
        Assert.False(IsAllowed(address));
        Assert.True(IsAllowed(address, isHttps: true));
    }

    [Theory]
    [InlineData("X-Forwarded-For")]
    [InlineData("Forwarded")]
    [InlineData("X-Real-IP")]
    [InlineData("Via")]
    public void Allows_RequestsThroughAProxy_IsRefused(string header)
    {
        Assert.False(IsAllowed("127.0.0.1", proxyHeader: header));
    }

    [Fact]
    public void Allows_AnUnknownAddress_IsRefused()
    {
        var context = new DefaultHttpContext();

        Assert.False(new PlainHttpRule([]).Allows(context));
    }

    private static bool IsAllowed(string address, bool isHttps = false, string? proxyHeader = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        context.Request.IsHttps = isHttps;
        if (proxyHeader is not null)
        {
            context.Request.Headers[proxyHeader] = "203.0.113.5";
        }

        return new PlainHttpRule([IPNetwork.Parse("100.64.0.0/10")]).Allows(context);
    }
}
