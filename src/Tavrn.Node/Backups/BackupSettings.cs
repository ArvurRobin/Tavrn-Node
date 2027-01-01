using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Backups;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Backups;

/// <summary>What Node Admins choose about backups.</summary>
/// <param name="IsOn">Whether the Node makes one every night.</param>
/// <param name="Folder">A full path. Empty for the folder "backups" in the data folder.</param>
/// <param name="Hour">When the nightly backup begins, in the time of the machine.</param>
/// <param name="Days">See <see cref="BackupRetention"/>.</param>
/// <param name="Weeks">See <see cref="BackupRetention"/>.</param>
[method: JsonConstructor]
internal sealed record BackupSettings(bool IsOn, string Folder, int Hour, int Days, int Weeks)
{
    /// <summary>Used until a Node Admin chooses something else.</summary>
    public static readonly BackupSettings Default = new(IsOn: true, Folder: "", Hour: 3, Days: 7, Weeks: 4);

    private const int LongestFolder = 1_000;
    private const int LastHour = 23;
    private const int MostDays = 30;

    // Deleted messages and accounts stay in the backups for that long.
    private const int MostWeeks = 12;
    private const int DaysPerWeek = 7;
    private const string Key = "backups";

    [JsonIgnore]
    public BackupRetention Retention => new(Days, Weeks);

    /// <summary>The longest time for which a nightly backup is kept.</summary>
    [JsonIgnore]
    public TimeSpan LongestKept => TimeSpan.FromDays(Math.Max(Days, (Weeks + 1) * DaysPerWeek));

    public static BackupSettings Read(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, Key);
        return stored is null ? Default : JsonSerializer.Deserialize(stored, BackupJson.Default.BackupSettings)!;
    }

    public void Write(SqliteConnection connection)
    {
        NodeSettingsTable.Write(connection, Key, JsonSerializer.Serialize(this, BackupJson.Default.BackupSettings));
    }

    public bool IsAllowed()
    {
        return Hour is >= 0 and <= LastHour
            && Days is >= 1 and <= MostDays
            && Weeks is >= 0 and <= MostWeeks
            && (Folder == "" || (Folder.Length <= LongestFolder && Path.IsPathFullyQualified(Folder)));
    }
}
