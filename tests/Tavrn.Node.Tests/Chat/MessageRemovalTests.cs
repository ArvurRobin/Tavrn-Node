using System.Text;
using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>What happens to the messages when their author, their channel or their Server goes.</summary>
public sealed class MessageRemovalTests : IAsyncLifetime
{
    private readonly TestChat _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Servers.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Leaving_KeepsTheMessagesWithTheirAuthor()
    {
        ulong message = await _test.SendAsync(_test.Anna, "I was here");

        await LeaveAsync(deletesMessages: false);

        await Accounts.RemoveMessagesAsync(TestEnd);
        Message left = await _test.ReadAsync(_test.Ben, message);
        Assert.Equal(("I was here", "Anna"), (left.Text, left.AuthorName));
    }

    [Fact]
    public async Task Leaving_TakesTheMessagesAlongOnRequestButOnlyOnThisServer()
    {
        ByteString inn = await _test.Servers.CreateServerAsync(_test.Anna, "Inn");
        ulong elsewhere = await SendToAsync(inn, "Elsewhere");
        ulong message = await _test.SendAsync(_test.Anna, "I was here");
        ulong other = await _test.SendAsync(_test.Ben, "Hello");
        await _test.ReactAsync(_test.Anna, other, "👍");

        await LeaveAsync(deletesMessages: true);
        await Accounts.RemoveMessagesAsync(TestEnd);

        Assert.True((await _test.ReadAsync(_test.Ben, message)).IsDeleted);
        Message kept = await _test.ReadAsync(_test.Ben, other);
        Assert.Equal("Hello", kept.Text);
        Assert.Empty(kept.Reactions);
        Assert.Equal(
            "Elsewhere",
            await Accounts.ReadAsync($"SELECT text FROM messages WHERE message_id = {elsewhere}", TestEnd));
    }

    [Fact]
    public async Task MessagesAfterTheReturn_StayEvenIfTheOldOnesAreStillBeingDeleted()
    {
        ulong old = await _test.SendAsync(_test.Anna, "Old");
        await LeaveAsync(deletesMessages: true);
        await _test.Servers.SucceedAsync(_test.Anna, new Request { JoinServer = new JoinServerRequest() });
        ulong later = await _test.SendAsync(_test.Anna, "New");

        await Accounts.RemoveMessagesAsync(TestEnd);

        Assert.True((await _test.ReadAsync(_test.Ben, old)).IsDeleted);
        Assert.Equal("New", (await _test.ReadAsync(_test.Ben, later)).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeletedAccount_HidesItsMessagesAtOnceOnlyIfItWantsThat(bool deletesMessages)
    {
        ulong message = await _test.SendAsync(_test.Anna, "My secret story");

        await DeleteAccountAsync(deletesMessages);

        Message seen = await _test.ReadAsync(_test.Ben, message);
        Assert.Equal((deletesMessages, ""), (seen.IsDeleted, seen.AuthorName));
        Assert.Equal(deletesMessages ? 0 : 1, (await _test.SearchAsync(_test.Ben, "story")).Length);
    }

    [Fact]
    public async Task RestoredAccount_GetsItsMessagesBack()
    {
        ulong message = await _test.SendAsync(_test.Anna, "My story");
        await DeleteAccountAsync(deletesMessages: true);

        Accounts.Clock.Now += AccountArchive.Lifetime - TimeSpan.FromDays(1);
        await Accounts.RemoveMessagesAsync(TestEnd);
        Assert.True(await Accounts.Database.WriteAsync(
            connection => AccountArchive.TryRestore(connection, _test.Anna, Accounts.Clock.Now),
            TestEnd));

        Message back = await _test.ReadAsync(_test.Ben, message);
        Assert.Equal(("My story", "Anna"), (back.Text, back.AuthorName));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AccountDeletedForGood_TakesOnlyTheMessagesAlongThatItShould(bool deletesMessages)
    {
        ulong message = await _test.SendAsync(_test.Anna, "My story");
        await DeleteAccountAsync(deletesMessages);

        Accounts.Clock.Now += AccountArchive.Lifetime;
        await Accounts.Database.WriteAsync(
            connection => AccountArchive.Empty(connection, Accounts.Clock.Now),
            TestEnd);
        await Accounts.RemoveMessagesAsync(TestEnd);

        Message left = await _test.ReadAsync(_test.Ben, message);
        Assert.Equal((deletesMessages ? "" : "My story", ""), (left.Text, left.AuthorName));
        Assert.Equal(
            deletesMessages ? 0L : 1L,
            await Accounts.ReadAsync("SELECT COUNT(*) FROM messages WHERE text <> ''", TestEnd));
    }

    [Fact]
    public async Task DeletedChannel_LosesAllItsMessagesInSteps()
    {
        ulong news = await _test.Servers.CreateChannelAsync("news");
        ulong kept = await _test.SendAsync(_test.Anna, "Stays");
        await _test.SendAsync(_test.Anna, "Goes", channel: news);
        await FillAsync(news, count: 250);

        var delete = new DeleteChannelRequest { ChannelId = news };
        await _test.Servers.SucceedAsync(_test.Owner, new Request { DeleteChannel = delete });

        Assert.Equal(["Stays"], await _test.SearchAsync(_test.Owner, "stays"));
        Assert.Empty(await _test.SearchAsync(_test.Owner, "goes"));
        await Accounts.RemoveMessagesAsync(TestEnd);
        Assert.Equal((1L, 0L), (await _test.CountAsync("messages"), await _test.CountAsync("message_removals")));
        Assert.Equal("Stays", (await _test.ReadAsync(_test.Ben, kept)).Text);
    }

    [Fact]
    public async Task DeletedServer_DisappearsCompletelyAfterThirtyDays()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Topic");
        await _test.SendAsync(_test.Anna, "A question", poll: new NewPoll { Options = { "Yes", "No" } });
        await _test.ReactAsync(_test.Ben, message, "👍");
        await _test.CreatePostFromAsync(_test.Owner, message, "Details");
        await FillAsync(_test.Channel, count: 150);
        await _test.Servers.SucceedAsync(_test.Owner, new Request { DeleteServer = new DeleteServerRequest() });

        Accounts.Clock.Now += ServerMessages.ArchiveTime - TimeSpan.FromDays(1);
        await Accounts.RemoveMessagesAsync(TestEnd);
        Assert.Equal(153L, await _test.CountAsync("messages"));

        Accounts.Clock.Now += TimeSpan.FromDays(1);
        await Accounts.RemoveMessagesAsync(TestEnd);
        foreach (string table in (string[])["servers", "messages", "reactions", "threads", "polls", "poll_options"])
        {
            Assert.Equal(0L, await _test.CountAsync(table));
        }
    }

    [Fact]
    public async Task DeletedForum_AlsoDisappearsFromTheSearch()
    {
        for (int i = 0; i < 30; i++)
        {
            await _test.CreatePostFromAsync(_test.Anna, await _test.SendAsync(_test.Anna, "x"), $"Rapunzel {i}");
        }

        var delete = new DeleteChannelRequest { ChannelId = _test.Forum };
        await _test.Servers.SucceedAsync(_test.Owner, new Request { DeleteChannel = delete });

        Assert.Empty(await _test.SearchAsync(_test.Owner, "rapunzel"));
        Assert.Equal(30L, await _test.CountAsync("removed_titles"));
        await Accounts.RemoveMessagesAsync(TestEnd);
        Assert.Equal(0L, await _test.CountAsync("removed_titles"));
        Assert.Equal(0L, await _test.CountAsync("title_search WHERE title_search MATCH 'rapunzel'"));
    }

    [Fact]
    public async Task LeavingAuthor_LosesAllTitles()
    {
        for (int i = 0; i < 45; i++)
        {
            await _test.CreatePostFromAsync(_test.Anna, await _test.SendAsync(_test.Ben, "x"), $"Rapunzel {i}");
        }

        var leave = new LeaveServerRequest { DeletesMessages = true };
        await _test.Servers.SucceedAsync(_test.Anna, new Request { LeaveServer = leave });
        await Accounts.RemoveMessagesAsync(TestEnd);

        Assert.Equal(45L, await _test.CountAsync("threads WHERE name = ''"));
        Assert.Equal(0L, await _test.CountAsync("title_search WHERE title_search MATCH 'rapunzel'"));
    }

    /// <summary>
    /// Whoever gets hold of the disk must not find what was deleted, neither in the search nor elsewhere.
    /// </summary>
    [Fact]
    public async Task DeletedText_IsOverwrittenOnTheDisk()
    {
        ulong deleted = await _test.SendAsync(_test.Anna, "Rumpelstiltskin lives here");
        ulong edited = await _test.SendAsync(_test.Anna, "Schneewittchen too");
        await _test.SendAsync(_test.Anna, "Dornröschen sleeps");

        await _test.DeleteAsync(_test.Anna, deleted);
        await _test.EditAsync(_test.Anna, edited, "nobody");
        await EmptyWriteAheadLogAsync();

        string file = Encoding.Latin1.GetString(await ReadDatabaseFileAsync());
        Assert.Contains("sleeps", file, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("umpelstiltskin", file, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("chneewittchen", file, StringComparison.OrdinalIgnoreCase);
    }

    private async Task LeaveAsync(bool deletesMessages)
    {
        var leave = new LeaveServerRequest { DeletesMessages = deletesMessages };
        await _test.Servers.SucceedAsync(_test.Anna, new Request { LeaveServer = leave });
    }

    private async Task DeleteAccountAsync(bool deletesMessages)
    {
        Assert.Equal(ArchiveResult.Archived, await Accounts.Database.WriteAsync(
            connection => AccountArchive.Add(connection, _test.Anna, deletesMessages, Accounts.Clock.Now),
            TestEnd));
    }

    private async Task<ulong> SendToAsync(ByteString server, string text)
    {
        var load = new Request { ServerId = server, LoadServer = new LoadServerRequest() };
        LoadedServer loaded = (await _test.Servers.SucceedAsync(_test.Anna, load)).LoadedServer;
        Request send = _test.Write(text, loaded.Access.Channels.Single(one => one.Name == "general").ChannelId);
        send.ServerId = server;
        return (await _test.Servers.SucceedAsync(_test.Anna, send)).CreatedId;
    }

    /// <summary>Adds many messages at once, without waiting for the limit each time.</summary>
    private async Task FillAsync(ulong channel, int count)
    {
        await Accounts.RunAsync(
            $"""
            WITH RECURSIVE numbers (n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < {count})
            INSERT INTO messages (server_number, channel_id, thread_id, author_id, sent_at, text)
            SELECT server_number, channel_id, 0, {_test.Ben.Value}, 1, 'Filler ' || n
            FROM numbers, channels WHERE channel_id = {channel}
            """,
            TestEnd);
    }

    private async Task EmptyWriteAheadLogAsync()
    {
        // Cannot run inside a change, so it needs a connection of its own.
        await using var connection = new SqliteConnection(
            $"Data Source={Path.Combine(Accounts.FolderPath, "tavrn.db")};Pooling=False");
        await connection.OpenAsync(TestEnd);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
        await command.ExecuteNonQueryAsync(TestEnd);
    }

    private async Task<byte[]> ReadDatabaseFileAsync()
    {
        await using var file = new FileStream(
            Path.Combine(Accounts.FolderPath, "tavrn.db"),
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        byte[] bytes = new byte[file.Length];
        await file.ReadExactlyAsync(bytes, TestEnd);
        return bytes;
    }
}
