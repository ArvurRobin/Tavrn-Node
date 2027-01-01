using Tavrn.Hosting.Storage;
using Tavrn.Hosting.Updates;
using Tavrn.Node.Reset;
using Tavrn.Node.Restore;
using Tavrn.Node.Updates;

namespace Tavrn.Node;

/// <summary>Starts the Tavrn Node, or runs one of its commands.</summary>
internal static class Program
{
    private const string ServiceName = "Tavrn Node";

    private static async Task<int> Main(string[] arguments)
    {
        StartOptions? options = StartOptions.Parse(arguments);
        if (options is null)
        {
            await Console.Error.WriteLineAsync(StartOptions.Usage);
            return ExitCode.NeedsAttention;
        }

        return options.Command switch
        {
            StartCommand.ResetNodeAdmin => NodeAdminReset.Run(options),
            StartCommand.Restore => await NodeRestore.RunAsync(options, CancellationToken.None),
            StartCommand.Move => NodeMove.Run(options),
            _ when options.IsStarted => await NodeHost.RunAsync(options, CancellationToken.None),
            _ => await StartAsync(options, arguments),
        };
    }

    /// <summary>
    /// Starts the newest version of the Node in a process of its own, and stays to watch it. So a failed update can be
    /// undone.
    /// </summary>
    private static async Task<int> StartAsync(StartOptions options, string[] arguments)
    {
        if (!DataFolderOpener.TryOpenDataFolder(options.DataFolder, out DataFolder? dataFolder))
        {
            return ExitCode.Failure;
        }

        var starterOptions = new StarterOptions(
            dataFolder,
            NodeReleases.Trust,
            NodeReleases.OwnVersion,
            Environment.ProcessPath!,
            arguments);
        return await ServiceRunner.RunAsync(
            ServiceName,
            (reportReady, stopping) => new Starter(starterOptions, reportReady).RunAsync(stopping));
    }
}
