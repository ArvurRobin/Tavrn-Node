using Tavrn.Hosting.Updates;

namespace Tavrn.Node;

/// <summary>What the person or service starting the Node asked for on the command line.</summary>
/// <param name="DataFolder">Where the Node keeps everything.</param>
internal sealed record StartOptions(string DataFolder)
{
    public const string Usage = """
        Usage: Tavrn.Node [--data-folder <path>]
               Tavrn.Node restore <backup> [--recovery-file <file>] [--without-deletions] [--data-folder <path>]
               Tavrn.Node move <new file> [--data-folder <path>]
               Tavrn.Node reset-node-admin [<username>] [--data-folder <path>]

          restore               Brings the whole Node back from a backup, or from the file of a move. Stop the Node before.
            --recovery-file     Needed on another machine, because only this file can open the backup there.
            --without-deletions Continues without the list of deletions. What people have deleted since the backup then
                                comes back.
          move                  Writes the whole Node into one file, to continue on another machine. Stop the Node before.
                                It does not start here any more afterwards.
          reset-node-admin      Lets a Node Admin who has lost every way to log in choose a new login. The name is only
                                needed if there are several Node Admins.
          --data-folder         Where the Node keeps its settings, database and logs.
                                Without it, the standard folder of the system is used.
        """;

    private const string DataFolderOption = "--data-folder";
    private const string RecoveryFileOption = "--recovery-file";
    private const string WithoutDeletionsOption = "--without-deletions";
    private const string ProgramName = "tavrn-node";

    public StartCommand Command { get; init; }

    /// <summary>Whose login is reset. Nothing if no name was given.</summary>
    public string? NodeAdmin { get; init; }

    /// <summary>The backup to restore, or the new file for a move.</summary>
    public string File { get; init; } = "";

    /// <summary>Opens a backup on another machine.</summary>
    public string? RecoveryFile { get; init; }

    /// <summary>True to restore although nobody knows what was deleted since.</summary>
    public bool IgnoresDeletions { get; init; }

    /// <summary>True if this process is the Node itself. Otherwise it starts the right version of it.</summary>
    public bool IsStarted { get; init; }

    /// <summary>True if the Node has to wait for its starter before it lets anybody in.</summary>
    public bool IsClosed { get; init; }

    /// <summary>Returns nothing if the arguments make no sense.</summary>
    public static StartOptions? Parse(string[] arguments)
    {
        var start = new StartOptions(Hosting.Storage.DataFolder.DefaultPath(ProgramName));
        return arguments switch
        {
            ["restore", { Length: > 0 } file, .. string[] rest] when !IsOption(file) =>
                ParseOptions(start with { Command = StartCommand.Restore, File = file }, rest),
            ["move", { Length: > 0 } file, .. string[] rest] when !IsOption(file) =>
                ParseOptions(start with { Command = StartCommand.Move, File = file }, rest),
            ["reset-node-admin", { Length: > 0 } username, .. string[] rest] when !IsOption(username) =>
                ParseOptions(start with { Command = StartCommand.ResetNodeAdmin, NodeAdmin = username }, rest),
            ["reset-node-admin", .. string[] rest] =>
                ParseOptions(start with { Command = StartCommand.ResetNodeAdmin }, rest),
            _ => ParseOptions(start, arguments),
        };
    }

    private static bool IsOption(string argument)
    {
        return argument.StartsWith("--", StringComparison.Ordinal);
    }

    private static StartOptions? ParseOptions(StartOptions options, string[] arguments)
    {
        return (options.Command, arguments) switch
        {
            (_, []) => options,
            (_, [DataFolderOption, { Length: > 0 } path, .. string[] rest]) =>
                ParseOptions(options with { DataFolder = path }, rest),
            (StartCommand.Restore, [RecoveryFileOption, { Length: > 0 } path, .. string[] rest]) =>
                ParseOptions(options with { RecoveryFile = path }, rest),
            (StartCommand.Restore, [WithoutDeletionsOption, .. string[] rest]) =>
                ParseOptions(options with { IgnoresDeletions = true }, rest),
            (StartCommand.Run, [StarterLink.StartedArgument, .. string[] rest]) =>
                ParseOptions(options with { IsStarted = true }, rest),
            (StartCommand.Run, [StarterLink.ClosedArgument, .. string[] rest]) =>
                ParseOptions(options with { IsClosed = true }, rest),
            _ => null,
        };
    }
}
