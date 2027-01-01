namespace Tavrn.Node;

/// <summary>What the person or service starting the Node asked for on the command line.</summary>
/// <param name="DataFolder">Where the Node keeps everything.</param>
/// <param name="ResetsNodeAdmin">True to give a locked-out Node Admin a new login, instead of running the Node.</param>
/// <param name="NodeAdmin">Whose login is reset. Nothing if no name was given.</param>
internal sealed record StartOptions(string DataFolder, bool ResetsNodeAdmin = false, string? NodeAdmin = null)
{
    public const string Usage = """
        Usage: Tavrn.Node [--data-folder <path>]
               Tavrn.Node reset-node-admin [<username>] [--data-folder <path>]

          reset-node-admin   Lets a Node Admin who has lost every way to log in choose a new login. The name is only
                             needed if there are several Node Admins.
          --data-folder      Where the Node keeps its settings, database and logs.
                             Without it, the standard folder of the system is used.
        """;

    private const string DataFolderOption = "--data-folder";
    private const string ResetCommand = "reset-node-admin";
    private const string ProgramName = "tavrn-node";

    /// <summary>Returns nothing if the arguments make no sense.</summary>
    public static StartOptions? Parse(string[] arguments)
    {
        return arguments switch
        {
            [ResetCommand, not DataFolderOption and { Length: > 0 } username, .. string[] rest] =>
                ParseDataFolder(rest) is string folder ? new StartOptions(folder, true, username) : null,
            [ResetCommand, .. string[] rest] =>
                ParseDataFolder(rest) is string folder ? new StartOptions(folder, true) : null,
            _ => ParseDataFolder(arguments) is string folder ? new StartOptions(folder) : null,
        };
    }

    private static string? ParseDataFolder(string[] arguments)
    {
        return arguments switch
        {
            [] => Hosting.Storage.DataFolder.DefaultPath(ProgramName),
            [DataFolderOption, { Length: > 0 } path] => path,
            _ => null,
        };
    }
}
