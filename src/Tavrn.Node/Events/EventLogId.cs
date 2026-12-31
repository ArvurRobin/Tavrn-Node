using System.Security.Cryptography;
using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Events;

/// <summary>
/// Names the list of events. An app compares it before it continues from an event number. After a restored backup, the
/// numbers start again at an earlier point and mean something else, so the list then needs a new name.
/// </summary>
internal static class EventLogId
{
    private const int LengthBytes = 16;

    /// <summary>Returns the name, and creates it when the Node starts for the first time.</summary>
    public static ByteString ReadOrCreate(SqliteConnection connection)
    {
        string? stored = NodeSettingsTable.Read(connection, NodeSettingsTable.EventLogId);
        if (stored is null)
        {
            stored = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(LengthBytes));
            NodeSettingsTable.Write(connection, NodeSettingsTable.EventLogId, stored);
        }

        return ByteString.CopyFrom(Convert.FromHexString(stored));
    }
}
