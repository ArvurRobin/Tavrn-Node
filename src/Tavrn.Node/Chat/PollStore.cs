using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Chat;

/// <summary>SQL for polls. A poll is a part of its message and has the same number.</summary>
internal static class PollStore
{
    private const string AddSql = """
        INSERT INTO polls (message_id, server_number, allows_several, ends_at)
        VALUES ($message, $server, $several, $endsAt)
        """;

    private const string AddOptionSql = """
        INSERT INTO poll_options (message_id, option_number, server_number, text)
        VALUES ($message, $option, $server, $text)
        """;

    private const string ReadSql = """
        SELECT allows_several, COALESCE(ends_at, 0), (
            SELECT COUNT(DISTINCT account_id) FROM poll_votes WHERE poll_votes.message_id = polls.message_id)
        FROM polls WHERE message_id = $message AND server_number = $server
        """;

    private const string ListOptionsSql = """
        SELECT text, (
            SELECT COUNT(*) FROM poll_votes
            WHERE poll_votes.message_id = poll_options.message_id
                AND poll_votes.option_number = poll_options.option_number)
        FROM poll_options WHERE message_id = $message AND server_number = $server ORDER BY option_number
        """;

    private const string ListVotesSql = """
        SELECT option_number FROM poll_votes
        WHERE message_id = $message AND account_id = $account AND server_number = $server ORDER BY option_number
        """;

    private const string RemoveVotesSql = """
        DELETE FROM poll_votes WHERE message_id = $message AND account_id = $account AND server_number = $server
        """;

    private const string AddVoteSql = """
        INSERT INTO poll_votes (message_id, option_number, account_id, server_number)
        VALUES ($message, $option, $account, $server)
        """;

    private const string CloseSql = """
        UPDATE polls SET ends_at = $now WHERE message_id = $message AND server_number = $server
        """;

    /// <param name="connection">The connection of the change.</param>
    /// <param name="server">Which Server.</param>
    /// <param name="message">The message that becomes a poll.</param>
    /// <param name="poll">The options, already checked.</param>
    public static void Add(SqliteConnection connection, ServerNumber server, long message, Poll poll)
    {
        connection.Run(
            AddSql,
            ("$message", message),
            ("$server", server.Value),
            ("$several", poll.AllowsSeveral ? 1 : 0),
            ("$endsAt", poll.EndsAtMs == 0 ? null : (long)poll.EndsAtMs));
        for (int i = 0; i < poll.Options.Count; i++)
        {
            connection.Run(
                AddOptionSql,
                ("$message", message),
                ("$option", i),
                ("$server", server.Value),
                ("$text", poll.Options[i].Text));
        }
    }

    /// <summary>Returns the poll with its votes, or nothing if the message is none.</summary>
    public static Poll? Find(SqliteConnection connection, ServerNumber server, long message)
    {
        Poll? poll = connection.ReadFirst(
            ReadSql,
            reader => new Poll
            {
                AllowsSeveral = reader.GetBoolean(0),
                EndsAtMs = (ulong)reader.GetInt64(1),
                VoterCount = (uint)reader.GetInt64(2),
            },
            ("$message", message),
            ("$server", server.Value));
        poll?.Options.AddRange(connection.ReadAll(
            ListOptionsSql,
            reader => new PollOption { Text = reader.GetString(0), Votes = (uint)reader.GetInt64(1) },
            ("$message", message),
            ("$server", server.Value)));
        return poll;
    }

    /// <summary>Adds the poll to a message that is one.</summary>
    /// <param name="connection">Any connection.</param>
    /// <param name="server">Which Server.</param>
    /// <param name="message">The message. Its own marks must already be there if an account is given.</param>
    /// <param name="account">Whose votes are added as well, or nothing.</param>
    public static void Fill(SqliteConnection connection, ServerNumber server, Message message, AccountId? account)
    {
        message.Poll = Find(connection, server, (long)message.MessageId);
        if (account is AccountId reader)
        {
            message.OwnMarks.Votes.AddRange(ListVotes(connection, server, (long)message.MessageId, reader));
        }
    }

    /// <summary>Returns the options that someone has chosen.</summary>
    public static List<uint> ListVotes(
        SqliteConnection connection,
        ServerNumber server,
        long message,
        AccountId account)
    {
        return connection.ReadAll(
            ListVotesSql,
            reader => (uint)reader.GetInt64(0),
            ("$message", message),
            ("$account", account.Value),
            ("$server", server.Value));
    }

    /// <summary>Replaces the votes of someone.</summary>
    public static void SetVotes(
        SqliteConnection connection,
        ServerNumber server,
        long message,
        AccountId account,
        IEnumerable<uint> options)
    {
        connection.Run(
            RemoveVotesSql,
            ("$message", message),
            ("$account", account.Value),
            ("$server", server.Value));
        foreach (uint option in options)
        {
            connection.Run(
                AddVoteSql,
                ("$message", message),
                ("$option", option),
                ("$account", account.Value),
                ("$server", server.Value));
        }
    }

    public static void Close(SqliteConnection connection, ServerNumber server, long message, long now)
    {
        connection.Run(CloseSql, ("$message", message), ("$server", server.Value), ("$now", now));
    }
}
