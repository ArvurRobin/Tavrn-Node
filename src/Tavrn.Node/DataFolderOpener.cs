using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Settings;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;

namespace Tavrn.Node;

/// <summary>
/// Opens the data folder and what is in it, one after the other. If something cannot be used, it tells the person at
/// the console why.
/// </summary>
internal static class DataFolderOpener
{
    public static bool TryOpenDataFolder(string path, [NotNullWhen(true)] out DataFolder? dataFolder)
    {
        try
        {
            dataFolder = DataFolder.Open(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The log lives inside this folder, so the console is the only place left to say it.
            Console.Error.WriteLine($"The data folder '{path}' cannot be used: {error.Message}");
            dataFolder = null;
            return false;
        }
    }

    /// <summary>Makes sure that no other Node works with the folder, which would destroy the database.</summary>
    public static bool TryLock(DataFolder dataFolder, [NotNullWhen(true)] out DataFolderLock? folderLock)
    {
        try
        {
            folderLock = DataFolderLock.TryTake(dataFolder);
        }
        catch (UnauthorizedAccessException error)
        {
            Console.Error.WriteLine($"The data folder '{dataFolder.Path}' cannot be used: {error.Message}");
            folderLock = null;
            return false;
        }

        if (folderLock is null)
        {
            Console.Error.WriteLine(
                $"A Tavrn Node is using the data folder '{dataFolder.Path}' at the moment. Stop it first.");
        }

        return folderLock is not null;
    }

    public static bool TryLoadSettings(DataFolder dataFolder, [NotNullWhen(true)] out NodeSettings? settings)
    {
        bool isLoaded = SettingsFile.TryLoadOrCreate(
            dataFolder.SettingsFile,
            NodeSettingsFormat.Default.NodeSettings,
            out settings,
            out string? problem);

        problem ??= settings?.FindProblem();
        if (isLoaded && settings is not null && problem is null)
        {
            return true;
        }

        Console.Error.WriteLine($"The settings file '{dataFolder.SettingsFile}' cannot be used: {problem}");
        settings = null;
        return false;
    }

    public static bool TryOpenDatabase(
        DataFolder dataFolder,
        [NotNullWhen(true)] out Database? database,
        out int exitCode)
    {
        exitCode = ExitCode.Success;
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(NodeHost).Assembly);
        try
        {
            if (Database.TryOpen(dataFolder.DatabaseFile, changes, TimeProvider.System, out database))
            {
                return true;
            }

            Console.Error.WriteLine(
                $"The database '{dataFolder.DatabaseFile}' was written by a newer version of the Tavrn Node. "
                + "Start that version, or restore the backup made before the update.");
            exitCode = ExitCode.NeedsAttention;
            return false;
        }
        catch (SqliteException error)
        {
            Console.Error.WriteLine($"The database '{dataFolder.DatabaseFile}' cannot be opened: {error.Message}");
            database = null;
            exitCode = IsDamaged(error) ? ExitCode.NeedsAttention : ExitCode.Failure;
            return false;
        }
    }

    /// <summary>Returns the keys, or nothing and the exit code if they cannot be used.</summary>
    public static async Task<(NodeKeys? Keys, int ExitCode)> OpenKeysAsync(
        DataFolder dataFolder,
        Database database,
        CancellationToken cancellationToken)
    {
        try
        {
            NodeKeysResult result = await new NodeKeyStore(dataFolder, database).OpenAsync(cancellationToken);
            if (result.Keys is not null)
            {
                return (result.Keys, ExitCode.Success);
            }

            Console.Error.WriteLine($"The data folder '{dataFolder.Path}' cannot be used: {result.Problem}");
            return (null, ExitCode.NeedsAttention);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
        {
            Console.Error.WriteLine($"The keys in '{dataFolder.Path}' cannot be used: {error.Message}");
            return (null, ExitCode.Failure);
        }
    }

    /// <summary>Other errors, such as a full disk or a locked file, can go away by themselves.</summary>
    private static bool IsDamaged(SqliteException error)
    {
        const int Corrupt = 11;
        const int NotADatabase = 26;
        return error.SqliteErrorCode is Corrupt or NotADatabase;
    }
}
