using Microsoft.Extensions.DependencyInjection;

namespace Tavrn.Node.Updates;

/// <summary>Adds everything about updates to the Node.</summary>
internal static class UpdateServices
{
    public static void AddUpdates(this IServiceCollection services, NodeSettings settings, bool hasStarter)
    {
        services.AddSingleton(new UpdateOptions(
            settings.UpdateAddress == "" ? null : new Uri(settings.UpdateAddress),
            NodeReleases.Trust,
            NodeReleases.OwnVersion,
            hasStarter));
        services.AddSingleton<NodeUpdates>();
        services.AddHostedService<UpdateSchedule>();
    }
}
