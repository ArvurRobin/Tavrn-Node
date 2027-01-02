using System.Globalization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Hosting.Updates;
using Tavrn.Node.Accounts;
using Tavrn.Node.Backups;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Restore;

/// <summary>
/// Brings the whole Node with all its Servers back from a backup, on this or another machine. The same command takes
/// the file of a move.
/// </summary>
/// <remarks>
/// Everything is prepared in a folder of its own. The data of the Node changes only in the last moment, and the old
/// data stays beside it.
/// </remarks>
internal static class NodeRestore
{
    private const string PreparedName = "restoring";

    private static readonly string[] s_partNames = [.. NodeKeyStore.AllNames, "settings.json", "tavrn.db"];

    /// <summary>Restores the Node, tells the person at the console what happened, and returns the exit code.</summary>
    public static async Task<int> RunAsync(StartOptions options, CancellationToken cancellationToken)
    {
        if (!File.Exists(options.File))
        {
            Console.Error.WriteLine($"The file '{options.File}' does not exist.");
            return ExitCode.NeedsAttention;
        }

        if (!StoppedNode.TryOpen(options.DataFolder, out StoppedNode? node, mayBeEmpty: true))
        {
            return ExitCode.NeedsAttention;
        }

        using (node)
        {
            string prepared = Path.Combine(node.DataFolder.Path, PreparedName);
            try
            {
                RemoveFolder(prepared);
                RestoredFiles.CreateFolder(prepared);
                await RestoreAsync(options, node.DataFolder, prepared, cancellationToken);
                return ExitCode.Success;
            }
            catch (RestoreException error)
            {
                return Fail(error.Message);
            }
            catch (Exception error) when (IsExpected(error))
            {
                return Fail($"The backup could not be restored: {error.Message}");
            }
            finally
            {
                RemoveFolder(prepared);
            }
        }
    }

    private static bool IsExpected(Exception error)
    {
        return error is IOException or UnauthorizedAccessException or InvalidDataException or SqliteException;
    }

    private static int Fail(string reason)
    {
        Console.Error.WriteLine(reason);
        return ExitCode.NeedsAttention;
    }

    private static void RemoveFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    private static async Task RestoreAsync(
        StartOptions options,
        DataFolder dataFolder,
        string prepared,
        CancellationToken cancellationToken)
    {
        await using FileStream file = File.OpenRead(options.File);
        (BackupReader backup, IReadOnlyList<Secret> keys) = RestoreKeys.Open(options, dataFolder, file, prepared);
        using (backup)
        {
            BackupManifest manifest = backup.Manifest;
            bool isMove = keys.Count == 0;
            Check(manifest);
            Console.Out.WriteLine($"Reading the data of {Show(manifest.CreatedAt)} ...");
            var contents = new RestoredContents(dataFolder.Path);
            backup.ExtractTo(name => s_partNames.Contains(name)
                ? Path.Combine(prepared, name)
                : contents.FindPath(name));

            string database = Path.Combine(prepared, "tavrn.db");
            if (!DatabaseCopy.IsIntact(database, Pace.WithoutRest(cancellationToken)))
            {
                throw new RestoreException("The database in the backup is damaged. Use another backup.");
            }

            IReadOnlyList<AccountId> kept = [];
            if (!isMove)
            {
                IReadOnlyList<Deletion> deletions = FindDeletions(options, dataFolder, manifest, keys);
                kept = await RestoredDatabase.PrepareAsync(
                    database,
                    deletions,
                    manifest.NewestDeletion,
                    cancellationToken);
            }

            string backupFolder = Path.GetDirectoryName(Path.GetFullPath(options.File))!;
            int lost = contents.Restore(
                database,
                new BackupFileStore(backupFolder, BackupMaker.Program, keys),
                Pace.WithoutRest(cancellationToken));
            List<string> others = contents.ListOthers(database);
            string? replaced = RestoredFiles.TakeOver(prepared, dataFolder, TimeProvider.System.GetUtcNow());
            if (replaced is not null)
            {
                contents.MoveTo(replaced, others);
            }

            new UpdateFiles(dataFolder).Abandon();
            NodeMove.ForgetMove(dataFolder);
            Report(manifest, isMove, kept, replaced);
            ReportLost(lost);
        }

        foreach (Secret key in keys)
        {
            key.Dispose();
        }
    }

    private static void Check(BackupManifest manifest)
    {
        if (manifest.Program != BackupMaker.Program)
        {
            throw new RestoreException("The file is a backup of another program.");
        }

        if (manifest.SchemaVersion > SchemaChanges.FromAssembly(typeof(NodeRestore).Assembly).Count)
        {
            throw new RestoreException(
                $"The backup was made by version {manifest.ProgramVersion} of the Tavrn Node. Install that or a newer "
                + "version first.");
        }
    }

    /// <summary>The list lies next to the backups. On the same machine, the old database can know even more.</summary>
    private static IReadOnlyList<Deletion> FindDeletions(
        StartOptions options,
        DataFolder dataFolder,
        BackupManifest manifest,
        IReadOnlyList<Secret> keys)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(options.File))!;
        List<Deletion>? saved = DeletionFile.Read(folder, manifest.ProgramId, keys);
        List<Deletion>? current = RestoredFiles.ReadDeletions(dataFolder, manifest.ProgramId);
        if (saved is null && current is null && !options.IgnoresDeletions)
        {
            throw new RestoreException(
                $"The list of deletions is missing. It is the file '{DeletionFile.Name}' in the folder of the backups, "
                + "so copy it next to this backup. Without it, messages and accounts that people have deleted since "
                + "the backup come back. If the list is lost, add --without-deletions.");
        }

        return [.. (saved ?? []).UnionBy(current ?? [], deletion => deletion.Id).OrderBy(deletion => deletion.Id)];
    }

    private static void Report(
        BackupManifest manifest,
        bool isMove,
        IReadOnlyList<AccountId> kept,
        string? replaced)
    {
        Console.Out.WriteLine($"The Node is as it was on {Show(manifest.CreatedAt)}. You can start it now.");
        if (!isMove)
        {
            Console.Out.WriteLine("Everybody has to log in again.");
        }

        foreach (AccountId account in kept)
        {
            Console.Out.WriteLine(
                $"The account {account} was deleted after the backup, but still owns a Server in it. Name another "
                + "Owner under \"Manage this Node\", and ask the person whether the account may be deleted again.");
        }

        if (replaced is not null)
        {
            Console.Out.WriteLine(
                $"The data from before is in '{replaced}'. Delete this folder once everything works.");
        }
    }

    private static void ReportLost(int files)
    {
        if (files > 0)
        {
            Console.Out.WriteLine(
                $"{files} uploaded files are missing. They lie in the folder '{BackupMaker.Program}-files' beside the "
                + "backups. Copy this folder next to the backup and run the command again to bring them back.");
        }
    }

    private static string Show(DateTimeOffset time)
    {
        return time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
}
