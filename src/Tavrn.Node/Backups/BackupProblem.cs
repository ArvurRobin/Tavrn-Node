using System.Text.Json.Serialization;

namespace Tavrn.Node.Backups;

/// <summary>Why there is no new backup. The page for Node Admins turns it into a sentence.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BackupProblem>))]
internal enum BackupProblem
{
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The folder is missing, for example because a disk is not connected, or the Node may not write.</summary>
    [JsonStringEnumMemberName("folderUnusable")]
    FolderUnusable,

    [JsonStringEnumMemberName("diskFull")]
    DiskFull,

    /// <summary>SQLite has found damage in the database itself. Older backups may still be fine.</summary>
    [JsonStringEnumMemberName("databaseDamaged")]
    DatabaseDamaged,

    /// <summary>The file did not contain what was written, so the disk may be broken.</summary>
    [JsonStringEnumMemberName("backupDamaged")]
    BackupDamaged,

    /// <summary>Another backup is being made at the moment.</summary>
    [JsonStringEnumMemberName("alreadyRunning")]
    AlreadyRunning,
}
