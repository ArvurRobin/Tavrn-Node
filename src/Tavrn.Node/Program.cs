using Tavrn.Node.Reset;

namespace Tavrn.Node;

/// <summary>Starts the Tavrn Node.</summary>
internal static class Program
{
    private static async Task<int> Main(string[] arguments)
    {
        StartOptions? options = StartOptions.Parse(arguments);
        if (options is null)
        {
            await Console.Error.WriteLineAsync(StartOptions.Usage);
            return ExitCode.NeedsAttention;
        }

        if (options.ResetsNodeAdmin)
        {
            return NodeAdminReset.Run(options);
        }

        return await NodeHost.RunAsync(options, CancellationToken.None);
    }
}
