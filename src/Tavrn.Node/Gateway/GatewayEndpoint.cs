using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Tavrn.Node.Login;
using Tavrn.Node.Presence;
using Tavrn.Protocol;

namespace Tavrn.Node.Gateway;

/// <summary>Puts the live connection on its web address.</summary>
internal static class GatewayEndpoint
{
    public static void AddGateway(this IServiceCollection services)
    {
        services.AddSingleton<LiveConnections>();
        services.AddSingleton<EventMessages>();
        services.AddSingleton<EventFeed>();
        services.AddHostedService(provider => provider.GetRequiredService<EventFeed>());
        services.AddHostedService<LiveConnectionCare>();
        services.AddSingleton<CatchUp>();
        services.AddSingleton<LiveSignals>();
        services.AddSingleton<OnlineStatus>();
        services.AddSingleton<PresenceFeed>();
        services.AddHostedService(provider => provider.GetRequiredService<PresenceFeed>());
        services.AddSingleton<LiveRequests>();
        services.AddSingleton<LiveGateway>();
    }

    public static void MapGateway(this WebApplication application)
    {
        // Tavrn has its own signs of life. The built-in ones would need a timer for each connection.
        application.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.Zero });

        ApiGate gate = application.Services.GetRequiredService<ApiGate>();
        LiveGateway gateway = application.Services.GetRequiredService<LiveGateway>();

        // For every method, because browsers open a WebSocket with another one than usual over HTTP/2.
        application.Map(ConnectionRules.Path, gate.ForUsers(gateway.RunAsync));
    }
}
