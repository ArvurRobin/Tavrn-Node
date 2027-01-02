using Tavrn.Node.Accounts;
using Tavrn.Node.Backups;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Backups;

/// <summary>Checks that the Node remembers what was deleted, and nothing else about it than numbers.</summary>
public sealed class DeletionListTests : IAsyncLifetime
{
    private readonly TestBackups _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task UsualWork_NotesNothing()
    {
        ulong message = await _test.Chat.SendAsync(_test.Chat.Anna, "Hello");
        await _test.Chat.EditAsync(_test.Chat.Anna, message, "Hello again");

        Assert.Empty(await _test.ListDeletionsAsync());
    }

    [Fact]
    public async Task Message_IsNotedWithItsNumber()
    {
        ulong message = await _test.Chat.SendAsync(_test.Chat.Anna, "secret");
        await _test.Chat.DeleteAsync(_test.Chat.Anna, message);

        Deletion deletion = Assert.Single(await _test.ListDeletionsAsync());
        Assert.Equal((DeletionKind.Message, 1L, (long)message), (deletion.Kind, deletion.Server, deletion.Item));
    }

    [Fact]
    public async Task ChannelAndThread_AreNotedOnceHoweverManyMessagesTheyHave()
    {
        ulong channel = await _test.Chat.Servers.CreateChannelAsync("news");
        ulong first = await _test.Chat.SendAsync(_test.Chat.Anna, "one");
        await _test.Chat.SendAsync(_test.Chat.Owner, "two", channel);
        ulong thread = await _test.Chat.CreatePostFromAsync(_test.Chat.Anna, first, "talk");
        await _test.Chat.SendAsync(_test.Chat.Ben, "three", _test.Chat.Forum, thread);

        await AskAsync(new Request { DeleteThread = new DeleteThreadRequest { ThreadId = thread, Reason = "x" } });
        await AskAsync(new Request { DeleteChannel = new DeleteChannelRequest { ChannelId = channel } });
        await _test.Accounts.RemoveMessagesAsync(TestEnd);

        Assert.Equal(
            [(DeletionKind.Thread, (long?)thread), (DeletionKind.Channel, (long?)channel)],
            (await _test.ListDeletionsAsync()).Select(one => (one.Kind, one.Item)));
    }

    [Fact]
    public async Task LeavingWithTheMessages_IsNotedUpToTheLastMessage()
    {
        ulong last = await _test.Chat.SendAsync(_test.Chat.Anna, "bye");
        var leave = new LeaveServerRequest { DeletesMessages = true };
        await _test.Chat.Servers.SucceedAsync(_test.Chat.Anna, new Request { LeaveServer = leave });

        Deletion deletion = Assert.Single(await _test.ListDeletionsAsync());
        Assert.Equal(DeletionKind.MessagesOfAuthor, deletion.Kind);
        Assert.Equal((_test.Chat.Anna.Value, (long)last), (deletion.Account, deletion.Item));
    }

    [Fact]
    public async Task ServerWithANewOwner_IsNotedAndSoIsItsDeletion()
    {
        var handOver = new HandOverServerRequest { NewOwnerId = (ulong)_test.Chat.Anna.Value };
        await AskAsync(new Request { HandOverServer = handOver });
        var delete = new Request { DeleteServer = new DeleteServerRequest() };
        await _test.Chat.Servers.SucceedAsync(_test.Chat.Anna, delete);
        var restore = new Request { RestoreServer = new RestoreServerRequest() };
        await _test.Chat.Servers.SucceedAsync(_test.Chat.Anna, restore);

        List<Deletion> deletions = await _test.ListDeletionsAsync();
        Assert.Equal(
            [DeletionKind.NewOwner, DeletionKind.Server, DeletionKind.Server],
            deletions.Select(one => one.Kind));
        Assert.Equal(_test.Chat.Anna.Value, deletions[0].Account);
        Assert.NotNull(deletions[1].HappenedAt);
        Assert.Null(deletions[2].HappenedAt);
    }

    [Fact]
    public async Task Account_IsNotedWhenItIsDeletedAndRestoredButNotWhenItIsEmptied()
    {
        long account = _test.Chat.Anna.Value;
        await RunAsync($"UPDATE accounts SET deleted_at = 5, deletes_messages = 1 WHERE account_id = {account}");
        await RunAsync($"UPDATE accounts SET deleted_at = NULL WHERE account_id = {account}");
        await RunAsync($"UPDATE accounts SET deleted_at = 6, deletes_messages = 0 WHERE account_id = {account}");
        await RunAsync($"UPDATE accounts SET username = NULL, deleted_at = NULL WHERE account_id = {account}");

        Assert.Equal(
            [(5L, true), (null, true), ((long?)6L, false)],
            (await _test.ListDeletionsAsync()).Select(one => (one.HappenedAt, one.Flag)));
    }

    [Fact]
    public async Task RefusedSignUp_IsNoted()
    {
        AccountId account = await _test.Accounts.SignUpAsync("Carl", TestEnd);
        await RunAsync($"UPDATE accounts SET is_waiting = 1 WHERE account_id = {account.Value}");
        await _test.Accounts.Database.WriteAsync(
            connection =>
            {
                AccountStore.RemoveWaiting(connection, account);
                return true;
            },
            TestEnd);

        Deletion deletion = Assert.Single(await _test.ListDeletionsAsync());
        Assert.Equal((DeletionKind.RefusedAccount, account.Value), (deletion.Kind, deletion.Account));
    }

    private Task<Reply> AskAsync(Request request)
    {
        return _test.Chat.Servers.SucceedAsync(_test.Chat.Owner, request);
    }

    private Task<int> RunAsync(string sql)
    {
        return _test.Accounts.RunAsync(sql, TestEnd);
    }
}
