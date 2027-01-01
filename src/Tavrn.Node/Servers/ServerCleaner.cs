using Microsoft.Data.Sqlite;
using Tavrn.Node.ActionLogs;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>Deletes what the Servers must not keep any longer. Runs once a day.</summary>
internal static class ServerCleaner
{
    /// <summary>How long the log of the Node itself is kept.</summary>
    public static readonly TimeSpan NodeLogLifetime = TimeSpan.FromDays(365);

    /// <returns>How many entries were deleted.</returns>
    public static int RemoveOld(SqliteConnection connection, DateTimeOffset now)
    {
        long nowMs = now.ToUnixTimeMilliseconds();
        int removed = ServerStore.RemoveOld(
            connection,
            (now - ServerMessages.ArchiveTime).ToUnixTimeMilliseconds())
            + JoinStore.RemoveOldInvites(connection, nowMs)
            + JoinStore.RemoveOldApplications(
                connection,
                (now - Joining.ApplicationLifetime).ToUnixTimeMilliseconds())
            + MemberStore.RemoveOldTimeOuts(connection, nowMs)
            + ActionLogStore.RemoveOld(
                connection,
                server: null,
                (now - NodeLogLifetime).ToUnixTimeMilliseconds());

        // Each Server decides itself how long its log is kept, within what the Node allows.
        foreach (ServerNumber server in ServerStore.ListNumbers(connection))
        {
            uint days = SettingStore.Read(connection, server, ServerSetting.LogDays).Value;
            removed += ActionLogStore.RemoveOld(connection, server, now.AddDays(-days).ToUnixTimeMilliseconds());
        }

        return removed;
    }
}
