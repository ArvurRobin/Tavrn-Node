namespace Tavrn.Server;

/// <summary>What the person or service starting the Server asked for on the command line.</summary>
internal sealed record StartOptions(string DataFolder)
{
    public const string Usage = """
        Usage: Tavrn.Server [--data-folder <path>]

          --data-folder   Where the Server keeps its settings, database and logs.
                          Without it, the standard folder of the system is used.
        """;

    private const string DataFolderOption = "--data-folder";
    private const string ProgramName = "tavrn-server";

    /// <summary>Returns nothing if the arguments make no sense.</summary>
    public static StartOptions? Parse(string[] arguments)
    {
        return arguments switch
        {
            [] => new StartOptions(Hosting.Storage.DataFolder.DefaultPath(ProgramName)),
            [DataFolderOption, { Length: > 0 } path] => new StartOptions(path),
            _ => null,
        };
    }
}
