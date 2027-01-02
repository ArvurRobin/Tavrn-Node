using Google.Protobuf;
using Tavrn.Hosting.Backups;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Backups;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Restore;

/// <summary>Brings a lost Node with several Servers back on another machine with the finished program.</summary>
public sealed class NodeRestoreTests : IAsyncLifetime
{
    private readonly TestBackups _test = new();
    private readonly RestoreCommand _other = new();
    private ByteString _inn = ByteString.Empty;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _inn = await _test.Chat.Servers.CreateServerAsync(_test.Chat.Ben, "Inn");
    }

    public async ValueTask DisposeAsync()
    {
        _other.Dispose();
        await _test.DisposeAsync();
    }

    [Fact]
    public async Task Restore_OnAnotherMachine_BringsBackAllServersAndStarts()
    {
        await _test.Chat.SendAsync(_test.Chat.Anna, "Hello Tavern");
        await SendToInnAsync("Hello Inn");
        await _test.Accounts.StartSessionAsync(_test.Chat.Anna, TestEnd);
        await _test.Accounts.RunAsync("UPDATE accounts SET is_node_admin = 1 WHERE username = 'Owner'", TestEnd);
        string backup = await _test.CreateAsync();

        (int exitCode, string output, string errors) = await RestoreAsync(backup);

        Assert.Equal("", errors);
        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Contains("You can start it now.", output, StringComparison.Ordinal);
        Assert.Equal(2L, _other.Read("SELECT COUNT(*) FROM servers"));
        Assert.Equal(1L, _other.Read("SELECT COUNT(*) FROM messages WHERE text = 'Hello Tavern'"));
        Assert.Equal(1L, _other.Read("SELECT COUNT(*) FROM messages WHERE text = 'Hello Inn'"));
        Assert.Equal(0L, _other.Read("SELECT COUNT(*) FROM sessions"));
        Assert.Equal(
            await File.ReadAllBytesAsync(Path.Combine(_test.Accounts.FolderPath, "node.key"), TestEnd),
            await File.ReadAllBytesAsync(_other.PathOf("node.key"), TestEnd));
        Assert.Empty(Directory.GetDirectories(_other.Folder, "restoring"));
        await StartNodeAsync();
    }

    [Fact]
    public async Task Restore_DeletesAgainWhatPeopleHaveDeletedSince()
    {
        ulong kept = await _test.Chat.SendAsync(_test.Chat.Anna, "stays");
        ulong deleted = await _test.Chat.SendAsync(_test.Chat.Anna, "goes");
        ulong channel = await _test.Chat.Servers.CreateChannelAsync("old");
        ulong inChannel = await _test.Chat.SendAsync(_test.Chat.Owner, "goes too", channel);
        ulong thread = await _test.Chat.CreatePostFromAsync(_test.Chat.Anna, kept, "talk");
        ulong inThread = await _test.Chat.SendAsync(_test.Chat.Anna, "and this", _test.Chat.Forum, thread);
        AccountId carl = await _test.Chat.Servers.AddMemberAsync("Carl");
        ulong fromCarl = await _test.Chat.SendAsync(carl, "also this");
        string backup = await _test.CreateAsync();

        await _test.Chat.DeleteAsync(_test.Chat.Anna, deleted);
        await AskAsync(new Request { DeleteThread = new DeleteThreadRequest { ThreadId = thread, Reason = "x" } });
        await AskAsync(new Request { DeleteChannel = new DeleteChannelRequest { ChannelId = channel } });
        var leave = new Request { LeaveServer = new LeaveServerRequest { DeletesMessages = true } };
        await _test.Chat.Servers.SucceedAsync(carl, leave);
        var deleteInn = new Request { ServerId = _inn, DeleteServer = new DeleteServerRequest() };
        await _test.Chat.Servers.SucceedAsync(_test.Chat.Ben, deleteInn);
        await ArchiveAsync(_test.Chat.Anna);
        await _test.Backups.SaveDeletionsAsync(TestEnd);

        (int exitCode, _, string errors) = await RestoreAsync(backup);

        Assert.Equal((ExitCode.Success, ""), (exitCode, errors));
        Assert.Equal("stays", ReadText(kept));
        Assert.Equal("", ReadText(deleted));
        Assert.NotNull(_other.Read("SELECT deleted_at FROM servers WHERE name = 'Inn'"));
        Assert.NotNull(_other.Read($"SELECT deleted_at FROM accounts WHERE account_id = {_test.Chat.Anna.Value}"));
        Assert.Equal(0L, _other.Read($"SELECT COUNT(*) FROM channels WHERE channel_id = {channel}"));
        Assert.Equal(0L, _other.Read($"SELECT COUNT(*) FROM threads WHERE thread_id = {thread}"));

        // The messages of the three larger deletions are waiting to be removed, like on the lost Node.
        Assert.Equal(3L, _other.Read("SELECT COUNT(*) FROM message_removals"));
        Assert.Equal(
            (await _test.ListDeletionsAsync()).Count,
            (int)(long)_other.Read("SELECT COUNT(*) FROM deletions")!);
        Assert.True(inChannel > 0 && inThread > 0 && fromCarl > 0);
    }

    [Fact]
    public async Task Restore_NeverUsesANumberAgain()
    {
        string backup = await _test.CreateAsync();
        ulong lost = await _test.Chat.SendAsync(_test.Chat.Anna, "after the backup");

        await RestoreAsync(backup);

        long next = (long)_other.Read("SELECT seq FROM sqlite_sequence WHERE name = 'messages'")!;
        Assert.True(next > (long)lost);
        Assert.Equal(0L, _other.Read("SELECT COUNT(*) FROM sqlite_sequence WHERE seq < 1000000000"));
    }

    [Fact]
    public async Task Restore_WhereADeletedAccountStillOwnsAServer_KeepsItAndSaysSo()
    {
        string backup = await _test.CreateAsync();

        // Dora has joined after the backup, so the restored Node cannot give the Server to this account.
        AccountId dora = await _test.Chat.Servers.AddMemberAsync("Dora");
        var handOver = new HandOverServerRequest { NewOwnerId = (ulong)dora.Value };
        await AskAsync(new Request { HandOverServer = handOver });
        await ArchiveAsync(_test.Chat.Owner);
        await _test.Backups.SaveDeletionsAsync(TestEnd);

        (int exitCode, string output, _) = await RestoreAsync(backup);

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Contains($"The account {_test.Chat.Owner} was deleted", output, StringComparison.Ordinal);
        Assert.Null(_other.Read($"SELECT deleted_at FROM accounts WHERE account_id = {_test.Chat.Owner.Value}"));
    }

    [Fact]
    public async Task Restore_WithoutTheListOfDeletions_NeedsAConfirmation()
    {
        string backup = CopyAlone(await _test.CreateAsync());

        (int refused, _, string errors) = await RestoreAsync(backup);

        Assert.Equal(ExitCode.NeedsAttention, refused);
        Assert.Contains("--without-deletions", errors, StringComparison.Ordinal);
        Assert.False(File.Exists(_other.PathOf("tavrn.db")));

        (int exitCode, _, _) = await RestoreAsync(backup, "--without-deletions");
        Assert.Equal(ExitCode.Success, exitCode);
    }

    [Fact]
    public async Task Restore_OnTheSameMachine_NeedsNoRecoveryFileAndKeepsTheOldData()
    {
        ulong message = await _test.Chat.SendAsync(_test.Chat.Anna, "goes");
        string backup = CopyAlone(await _test.CreateAsync());
        await _test.Chat.DeleteAsync(_test.Chat.Anna, message);

        // The Node itself has to keep running for the clean-up of the test, so its files are copied.
        var pace = Pace.WithoutRest(TestEnd);
        DatabaseCopy.Create(_test.DataFolder.DatabaseFile, _other.PathOf("tavrn.db"), pace);
        foreach (string name in new[] { "node.key", "backup.key", "secrets.key" })
        {
            File.Copy(Path.Combine(_test.Accounts.FolderPath, name), _other.PathOf(name));
        }

        await File.WriteAllTextAsync(_other.PathOf("settings.json"), """{ "port": 9999 }""", TestEnd);

        (int exitCode, string output, string errors) = await _other.RunAsync(null, "restore", backup);

        Assert.Equal((ExitCode.Success, ""), (exitCode, errors));
        Assert.Equal("", ReadText(message));
        Assert.Contains("9999", await File.ReadAllTextAsync(_other.PathOf("settings.json"), TestEnd));
        string replaced = Assert.Single(Directory.GetDirectories(_other.Folder, "replaced-*"));
        Assert.Contains(replaced, output, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(replaced, "tavrn.db")));
        Assert.True(File.Exists(Path.Combine(replaced, "node.key")));
    }

    [Fact]
    public async Task Restore_WithoutKeysOrWithWrongOnes_IsRefused()
    {
        string backup = await _test.CreateAsync();
        string recoveryFile = _test.SaveRecoveryFile();
        await using var stranger = new TestBackups();
        await stranger.OpenAsync();

        (int noKeys, _, string needed) = await _other.RunAsync(null, "restore", backup);
        (int wrong, _, string password) =
            await _other.RunAsync("a wrong password", "restore", backup, "--recovery-file", recoveryFile);
        (int other, _, string keys) = await _other.RunAsync(
            TestBackups.RecoveryPassword,
            "restore",
            backup,
            "--recovery-file",
            stranger.SaveRecoveryFile());

        Assert.All([noKeys, wrong, other], exitCode => Assert.Equal(ExitCode.NeedsAttention, exitCode));
        Assert.Contains("Add --recovery-file", needed, StringComparison.Ordinal);
        Assert.Contains("Is the password right?", password, StringComparison.Ordinal);
        Assert.Contains("cannot be opened", keys, StringComparison.Ordinal);
        Assert.False(File.Exists(_other.PathOf("tavrn.db")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public async Task Restore_OfADamagedFile_ChangesNothing(double place)
    {
        string backup = await _test.CreateAsync();
        byte[] content = await File.ReadAllBytesAsync(backup, TestEnd);
        content[(int)((content.Length - 1) * place)] ^= 1;
        await File.WriteAllBytesAsync(backup, content, TestEnd);

        (int exitCode, _, string errors) = await RestoreAsync(backup);

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.NotEqual("", errors);
        Assert.False(File.Exists(_other.PathOf("tavrn.db")));
        Assert.False(Directory.Exists(_other.PathOf("restoring")));
    }

    [Fact]
    public async Task Restore_OfANewerVersion_IsRefused()
    {
        await _test.Accounts.RunAsync(
            "INSERT INTO schema_version SELECT 9999, name, applied_at FROM schema_version LIMIT 1",
            TestEnd);
        string backup = await _test.CreateAsync();

        (int exitCode, _, string errors) = await RestoreAsync(backup);

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.Contains("newer version first", errors, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_WhileTheNodeRuns_IsRefused()
    {
        string backup = await _test.CreateAsync();
        using var node = new RunningNode();
        await node.StartAsync(TestEnd);

        (int exitCode, _, string errors) = await RestoreCommand.RunInAsync(
            node.FolderPath,
            TestBackups.RecoveryPassword,
            "restore",
            backup,
            "--recovery-file",
            _test.SaveRecoveryFile());

        Assert.NotEqual(ExitCode.Success, exitCode);
        Assert.NotEqual("", errors);
    }

    [Fact]
    public async Task Restore_OfAMissingFile_IsRefused()
    {
        (int exitCode, _, string errors) = await _other.RunAsync(null, "restore", "missing");

        Assert.Equal(ExitCode.NeedsAttention, exitCode);
        Assert.Contains("does not exist", errors, StringComparison.Ordinal);
    }

    private Task<(int ExitCode, string Output, string Errors)> RestoreAsync(string backup, params string[] more)
    {
        string[] arguments = ["restore", backup, "--recovery-file", _test.SaveRecoveryFile(), .. more];
        return _other.RunAsync(TestBackups.RecoveryPassword, arguments);
    }

    private object? ReadText(ulong message)
    {
        return _other.Read($"SELECT text FROM messages WHERE message_id = {message}");
    }

    /// <summary>Copies the backup, but not the list of deletions next to it.</summary>
    private string CopyAlone(string backup)
    {
        string folder = Directory.CreateDirectory(_other.PathOf("copied")).FullName;
        string copy = Path.Combine(folder, Path.GetFileName(backup));
        File.Copy(backup, copy);
        return copy;
    }

    private Task<Reply> AskAsync(Request request)
    {
        return _test.Chat.Servers.SucceedAsync(_test.Chat.Owner, request);
    }

    private async Task SendToInnAsync(string text)
    {
        var load = new Request { ServerId = _inn, LoadServer = new LoadServerRequest() };
        LoadedServer inn = (await _test.Chat.Servers.SucceedAsync(_test.Chat.Ben, load)).LoadedServer;
        Request message = _test.Chat.Write(text, channel: inn.Access.Channels[0].ChannelId);
        message.ServerId = _inn;
        await _test.Chat.Servers.SucceedAsync(_test.Chat.Ben, message);
    }

    private async Task ArchiveAsync(AccountId account)
    {
        await _test.Accounts.Database.WriteAsync(
            connection =>
            {
                long now = _test.Accounts.Clock.Now.ToUnixTimeMilliseconds();
                AccountDeletionStore.Archive(connection, account, deletesMessages: false, now);
                return true;
            },
            TestEnd);
    }

    private async Task StartNodeAsync()
    {
        TestSettings.WriteWithFreePort(_other.PathOf("settings.json"));
        using NodeProgram node = NodeProgram.Start(_other.Folder);
        string log = await node.WaitForLogAsync("INFO NodeStarted", TestEnd);
        Assert.DoesNotContain("SetupNeeded", log, StringComparison.Ordinal);
    }
}
