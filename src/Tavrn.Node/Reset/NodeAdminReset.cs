using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Reset;

/// <summary>
/// The way back in for a Node Admin who has lost the password, the phone and all backup codes. It works only on the
/// machine itself, for someone who may change the data folder. Whoever may do that controls the Node anyway.
/// </summary>
/// <remarks>The Node can keep running meanwhile.</remarks>
internal static class NodeAdminReset
{
    // Shorter than for a link that someone has to pass on. Whoever needs more time runs the command again.
    private static readonly TimeSpan s_lifetime = TimeSpan.FromHours(1);

    // The same protection as in the Node itself: a saved change survives a power cut, and the old login is overwritten
    // instead of only marked as free.
    private const string ConnectionSetup = """
        PRAGMA synchronous = FULL;
        PRAGMA secure_delete = ON;
        PRAGMA foreign_keys = ON;
        """;

    private const string ReadSchemaVersionSql = "SELECT MAX(number) FROM schema_version";

    /// <summary>Resets the login, shows the link for a new one in the console, and returns the exit code.</summary>
    public static int Run(StartOptions options)
    {
        // Checked first, because opening the folder would create it.
        if (!Directory.Exists(options.DataFolder))
        {
            return Refuse($"The data folder '{options.DataFolder}' does not exist.");
        }

        if (!DataFolderOpener.TryOpenDataFolder(options.DataFolder, out DataFolder? dataFolder))
        {
            return ExitCode.Failure;
        }

        if (!File.Exists(dataFolder.DatabaseFile))
        {
            return Refuse($"The folder '{dataFolder.Path}' holds no data of a Node.");
        }

        if (!DataFolderOpener.TryLoadSettings(dataFolder, out NodeSettings? settings))
        {
            return ExitCode.NeedsAttention;
        }

        try
        {
            using SqliteConnection connection = Connect(dataFolder.DatabaseFile);
            return Reset(connection, options.NodeAdmin, settings.Port);
        }
        catch (SqliteException error)
        {
            Console.Error.WriteLine($"The database '{dataFolder.DatabaseFile}' cannot be used: {error.Message}");
            return ExitCode.Failure;
        }
    }

    /// <summary>
    /// Opens the database without bringing it up to date, which would break a running Node of an older version.
    /// </summary>
    private static SqliteConnection Connect(string path)
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
        };

        var connection = new SqliteConnection(settings.ConnectionString);
        try
        {
            connection.Open();
            connection.Run(ConnectionSetup);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static int Reset(SqliteConnection connection, string? username, int port)
    {
        // Waits while the Node is saving something, and keeps the Node from saving until this is done.
        using SqliteTransaction transaction = connection.BeginTransaction();
        if (connection.ReadValue(ReadSchemaVersionSql) is not long version || version != CountSchemaChanges())
        {
            return Refuse(
                "The database belongs to another version of the Tavrn Node. Use the program that runs this Node, and "
                + "after an update start the Node once before.");
        }

        List<AccountOwner> nodeAdmins = AccountCareStore.ListNodeAdmins(connection);
        if (nodeAdmins.Count == 0)
        {
            return Refuse("This Node has no Node Admin yet. Start it and follow its setup page.");
        }

        if (Choose(nodeAdmins, username) is not AccountOwner chosen)
        {
            string names = string.Join(", ", nodeAdmins.Select(nodeAdmin => nodeAdmin.Username));
            return Refuse(username is null
                ? $"There are several Node Admins. Add the name of one of them to the command: {names}"
                : $"There is no Node Admin '{username}'. These can be reset: {names}");
        }

        var code = OneTimeCode.Create();
        long expiresAt = (TimeProvider.System.GetUtcNow() + s_lifetime).ToUnixTimeMilliseconds();
        AccountCareStore.ResetLogin(connection, chosen.Id, code.Hash(), expiresAt);

        // The other Node Admins should notice it. The command cannot know who sits at the machine, so the entry names
        // the account itself.
        connection.LogForNode(
            new ActionEntry(LoggedAction.RecoveryCommandUsed, chosen.Id, Account: chosen.Id),
            TimeProvider.System);
        transaction.Commit();
        ShowLink(chosen.Username, code, port);
        return ExitCode.Success;
    }

    private static int CountSchemaChanges()
    {
        return SchemaChanges.FromAssembly(typeof(NodeAdminReset).Assembly).Count;
    }

    private static AccountOwner? Choose(List<AccountOwner> nodeAdmins, string? username)
    {
        if (username is null)
        {
            return nodeAdmins.Count == 1 ? nodeAdmins[0] : null;
        }

        return nodeAdmins.Find(one => one.Username.Equals(username, StringComparison.OrdinalIgnoreCase));
    }

    /// <remarks>Only the console shows the link. The technical log keeps its files for days.</remarks>
    private static void ShowLink(string username, OneTimeCode code, int port)
    {
        Console.Out.WriteLine($"""
            The old login of {username} no longer works, and all devices are logged out.
            To choose a new password and authenticator, open this link on this machine while the Node is running:

            http://localhost:{port}/reset/#code={code.Reveal()}

            It works once, within {s_lifetime.TotalMinutes} minutes. Do not give it to anyone.
            If it has expired, run this command again.
            """);
    }

    private static int Refuse(string reason)
    {
        Console.Error.WriteLine(reason);
        return ExitCode.NeedsAttention;
    }
}
