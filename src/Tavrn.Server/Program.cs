namespace Tavrn.Server;

/// <summary>Starts the Tavrn Server.</summary>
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

        return await ServerHost.RunAsync(options, CancellationToken.None);
    }
}
