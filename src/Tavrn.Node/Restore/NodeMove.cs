using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Backups;
using Tavrn.Node.Files;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Restore;

/// <summary>
/// Writes the whole Node into one file that a password protects, to continue on another machine. Afterwards, the Node
/// does not start here any more: two copies of the same Node would confuse every app.
/// </summary>
internal static class NodeMove
{
    private const string MarkName = "moved.txt";

    /// <summary>Tells whether the Node now runs somewhere else.</summary>
    public static bool IsMoved(DataFolder dataFolder)
    {
        return File.Exists(MarkPath(dataFolder));
    }

    /// <summary>The Node has come back.</summary>
    public static void ForgetMove(DataFolder dataFolder)
    {
        File.Delete(MarkPath(dataFolder));
    }

    public static string MarkPath(DataFolder dataFolder)
    {
        return Path.Combine(dataFolder.Path, MarkName);
    }

    /// <summary>Writes the file and returns the exit code.</summary>
    public static int Run(StartOptions options)
    {
        string target = Path.GetFullPath(options.File);
        if (File.Exists(target))
        {
            return Refuse($"'{target}' already exists. Choose another name.");
        }

        if (!StoppedNode.TryOpen(options.DataFolder, out StoppedNode? node))
        {
            return ExitCode.NeedsAttention;
        }

        using (node)
        {
            string? password = ConsolePassword.AskForNew("New password for the file");
            if (password is null)
            {
                return Refuse(
                    $"The password needs at least {PasswordRules.ShortestLength} characters, twice the same ones.");
            }

            return Write(node.DataFolder, target, password);
        }
    }

    private static int Write(DataFolder dataFolder, string target, string password)
    {
        string copy = Path.Combine(dataFolder.Path, "backup-copy.db");
        var pace = Pace.WithoutRest(CancellationToken.None);
        try
        {
            DatabaseCopy.Create(dataFolder.DatabaseFile, copy, pace);
            if (!DatabaseCopy.IsIntact(copy, pace))
            {
                return Refuse("The database is damaged. Restore a backup first.");
            }

            BackupPart[] files = ListFiles(dataFolder, copy, out int lost);
            BackupFile.Write(
                target,
                Describe(copy),
                [.. ListParts(dataFolder, copy), .. files],
                password,
                pace);
            if (lost > 0)
            {
                Console.Error.WriteLine($"{lost} uploaded files are missing on this machine, and so in the file.");
            }

            File.WriteAllText(
                MarkPath(dataFolder),
                "This Node was moved to another machine. To use it here again, delete this file. Never run both.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
        {
            return Refuse($"The file could not be written: {error.Message}");
        }
        finally
        {
            File.Delete(copy);
        }

        Console.Out.WriteLine($"""
            The Node is now in the file '{target}'. It contains everything, also the keys of the Node.

            1. Install the Tavrn Node on the other machine, and stop it there.
            2. Copy the file there and run: Tavrn.Node restore <file>
            3. Start the Node there. If it works, delete the file, and the folder '{dataFolder.Path}' on this machine.

            The Node does not start here any more. If you change your mind, delete '{MarkPath(dataFolder)}'.
            """);
        return ExitCode.Success;
    }

    private static BackupManifest Describe(string copy)
    {
        using var connection = new SqliteConnection($"Data Source={copy};Mode=ReadOnly;Pooling=False");
        connection.Open();
        return BackupMaker.Describe(connection, TimeProvider.System.GetUtcNow());
    }

    private static BackupPart[] ListParts(DataFolder dataFolder, string copy)
    {
        return
        [
            .. NodeKeyStore.AllNames.Select(name => BackupPart.FromFile(name, Path.Combine(dataFolder.Path, name))),
            BackupPart.FromFile(Path.GetFileName(dataFolder.SettingsFile), dataFolder.SettingsFile),
            BackupPart.FromFile(Path.GetFileName(dataFolder.DatabaseFile), copy),
        ];
    }

    private static BackupPart[] ListFiles(DataFolder dataFolder, string copy, out int lost)
    {
        using var connection = new SqliteConnection($"Data Source={copy};Mode=ReadOnly;Pooling=False");
        connection.Open();
        var folder = new ContentFolder(dataFolder.Path);
        StoredFile[] all = [.. FileBackup.ListAll(connection)];
        StoredFile[] present = [.. all.Where(file => File.Exists(folder.PathOf(file.Hash)))];
        lost = all.Length - present.Length;
        return
        [
            .. present.Select(file =>
                BackupPart.FromFile(RestoredContents.PartName(file.Hash), folder.PathOf(file.Hash))),
        ];
    }

    private static int Refuse(string reason)
    {
        Console.Error.WriteLine(reason);
        return ExitCode.NeedsAttention;
    }
}
