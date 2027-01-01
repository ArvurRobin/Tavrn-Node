using System.Text.Json;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Updates;

/// <summary>What Node Admins choose about updates.</summary>
/// <param name="Mode">What happens when there is a new version.</param>
/// <param name="Hour">When it is installed automatically, in the time of the machine.</param>
internal sealed record UpdateSettings(UpdateMode Mode, int Hour)
{
    /// <summary>Used until a Node Admin chooses something else. An hour after the nightly backup.</summary>
    public static readonly UpdateSettings Default = new(UpdateMode.Notify, Hour: 4);

    private const int LastHour = 23;
    private const string Key = "updates";

    public static UpdateSettings Read(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, Key);
        return stored is null ? Default : JsonSerializer.Deserialize(stored, UpdateJson.Default.UpdateSettings)!;
    }

    public void Write(SqliteConnection connection)
    {
        NodeSettingsTable.Write(connection, Key, JsonSerializer.Serialize(this, UpdateJson.Default.UpdateSettings));
    }

    public bool IsAllowed()
    {
        return Enum.IsDefined(Mode) && Hour is >= 0 and <= LastHour;
    }
}
