using Microsoft.Extensions.DependencyInjection;

namespace Tavrn.Node.Backups;

/// <summary>Adds everything about backups to the Node.</summary>
internal static class BackupServices
{
    public static void AddBackups(this IServiceCollection services)
    {
        services.AddSingleton<NodeBackups>();
        services.AddHostedService<BackupSchedule>();
    }
}
