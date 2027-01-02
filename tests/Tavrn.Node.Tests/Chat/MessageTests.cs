using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Chat;

/// <summary>Sending, changing and reading messages.</summary>
public sealed class MessageTests : IAsyncLifetime
{
    private readonly TestChat _test = new();

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Message_IsReadByTheOthersInTheOrderOfSending()
    {
        ulong first = await _test.SendAsync(_test.Anna, "Hello\r\n  there \n");
        ulong second = await _test.SendAsync(_test.Ben, "Hi", replyTo: first);

        MessagePage page = await _test.LoadAsync(_test.Owner);

        Assert.False(page.HasMore);
        Assert.Equal([first, second], page.Messages.Select(message => message.MessageId));
        Message hello = page.Messages[0];
        Assert.Equal(("Anna", "Hello\n  there"), (hello.AuthorName, hello.Text));
        Assert.Equal((_test.Channel, 0ul, 0ul), (hello.ChannelId, hello.ThreadId, hello.EditedAtMs));
        Assert.Equal(first, page.Messages[1].ReplyToId);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n\t ")]
    [InlineData("bell\a")]
    public async Task Send_WithoutAProperText_IsRefused(string text)
    {
        Assert.Equal(ErrorCode.InvalidText, await _test.Servers.FailAsync(_test.Anna, _test.Write(text)));
    }

    [Fact]
    public async Task Send_TakesUpTo4000CharactersAtFirst()
    {
        await _test.SendAsync(_test.Anna, new string('a', 4000));

        Request tooLong = _test.Write(new string('a', 4001));
        Assert.Equal(ErrorCode.InvalidText, await _test.Servers.FailAsync(_test.Anna, tooLong));
    }

    [Fact]
    public async Task Send_IntoAHiddenOrVoiceChannel_FindsNothing()
    {
        ulong hidden = await _test.CreateHiddenChannelAsync("secret");
        var create = new CreateChannelRequest { Kind = ChannelKind.Voice, Name = "voice" };
        Reply voice = await _test.Servers.SucceedAsync(_test.Owner, new Request { CreateChannel = create });

        Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(_test.Anna, _test.Write("x", hidden)));
        Assert.Equal(
            ErrorCode.NotFound,
            await _test.Servers.FailAsync(_test.Anna, _test.Write("x", voice.CreatedId)));
    }

    [Fact]
    public async Task HiddenChannel_ShowsNothingOfItsMessages()
    {
        ulong hidden = await _test.CreateHiddenChannelAsync("secret");
        ulong message = await _test.SendAsync(_test.Owner, "Surprise party", hidden);

        var load = new Request { LoadMessages = new LoadMessagesRequest { ChannelId = hidden } };
        Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(_test.Anna, load));
        Assert.Equal(ErrorCode.NotFound, (await _test.ReactAsync(_test.Anna, message, "👍")).Error);
        Assert.Equal(ErrorCode.NotFound, (await _test.DeleteAsync(_test.Anna, message, "x")).Error);
        var report = new Request { Report = new ReportRequest { MessageId = message, Reason = "x" } };
        Assert.Equal(ErrorCode.NotFound, await _test.Servers.FailAsync(_test.Anna, report));
        Assert.Empty(await _test.SearchAsync(_test.Anna, "party"));
        Assert.Equal(["Surprise party"], await _test.SearchAsync(_test.Owner, "party"));
    }

    [Fact]
    public async Task Edit_KeepsOnlyTheNewText()
    {
        ulong message = await _test.SendAsync(_test.Anna, "My passwort is secret");

        Assert.Equal(ErrorCode.NotAllowed, (await _test.EditAsync(_test.Owner, message, "x")).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.EditAsync(_test.Anna, message, "Never mind")).Error);

        Message edited = await _test.ReadAsync(_test.Ben, message);
        Assert.Equal("Never mind", edited.Text);
        Assert.NotEqual(0ul, edited.EditedAtMs);
        Assert.Empty(await _test.SearchAsync(_test.Ben, "passwort"));
        Assert.Equal(["Never mind"], await _test.SearchAsync(_test.Ben, "never"));
    }

    [Fact]
    public async Task Edit_WithTheSameText_IsNoEdit()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Hello");

        await _test.EditAsync(_test.Anna, message, "Hello ");

        Assert.Equal(0ul, (await _test.ReadAsync(_test.Ben, message)).EditedAtMs);
    }

    [Fact]
    public async Task DeletedMessage_LeavesOnlyAnEmptyPlace()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Oops <@" + _test.Ben + ">");
        ulong answer = await _test.SendAsync(_test.Ben, "What?", replyTo: message);
        await _test.ReactAsync(_test.Ben, message, "👍");

        Assert.Equal(ErrorCode.Unspecified, (await _test.DeleteAsync(_test.Anna, message)).Error);

        MessagePage page = await _test.LoadAsync(_test.Ben);
        Message deleted = page.Messages[0];
        var expected = new Message
        {
            MessageId = message,
            ChannelId = _test.Channel,
            SentAtMs = deleted.SentAtMs,
            IsDeleted = true,
        };
        Assert.Equal(expected, deleted);
        Assert.Equal((answer, message), (page.Messages[1].MessageId, page.Messages[1].ReplyToId));
        Assert.Equal((0L, 0L), (await _test.CountAsync("reactions"), await _test.CountAsync("mentions")));
        Assert.Equal(ErrorCode.NotFound, (await _test.EditAsync(_test.Anna, message, "again")).Error);
        Assert.Equal(
            ErrorCode.NotFound,
            await _test.Servers.FailAsync(_test.Ben, _test.Write("late", replyTo: message)));

        // Nobody else was involved, so nobody is told.
        Assert.Empty(await _test.ListNoticesAsync(_test.Anna));
        Assert.DoesNotContain(await _test.Servers.ReadLogAsync(), entry => entry.Action == LoggedAction.MessageDeleted);
    }

    [Fact]
    public async Task Moderator_NeedsAReasonThatTheAuthorAndTheLogGet()
    {
        AccountId moderator = await _test.AddModeratorAsync("Mia");
        ulong message = await _test.SendAsync(_test.Anna, "Buy cheap things");

        Assert.Equal(ErrorCode.NotAllowed, (await _test.DeleteAsync(_test.Ben, message, "Spam")).Error);
        Assert.Equal(ErrorCode.InvalidReason, (await _test.DeleteAsync(moderator, message)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.DeleteAsync(moderator, message, "Spam")).Error);

        Notice notice = Assert.Single(await _test.ListNoticesAsync(_test.Anna));
        Assert.Equal(
            (NoticeKind.MessageDeleted, "general", "Spam", _test.Servers.Tavern),
            (notice.Kind, notice.Place, notice.Text, notice.ServerId));
        LogEntry entry = (await _test.Servers.ReadLogAsync())[0];
        Assert.Equal(
            (LoggedAction.MessageDeleted, "Mia", "Anna", "general", "Spam"),
            (entry.Action, entry.ActorName, entry.AccountName, entry.Subject, entry.Reason));
    }

    [Fact]
    public async Task Load_ReturnsPagesInBothDirections()
    {
        var all = new List<ulong>();
        for (int i = 0; i < 55; i++)
        {
            all.Add(await _test.SendAsync(_test.Anna, $"Message {i}"));
        }

        MessagePage newest = await _test.LoadAsync(_test.Ben);
        Assert.True(newest.HasMore);
        Assert.Equal(all.TakeLast(50), newest.Messages.Select(message => message.MessageId));

        MessagePage oldest = await _test.LoadAsync(_test.Ben, before: newest.Messages[0].MessageId);
        Assert.False(oldest.HasMore);
        Assert.Equal(all.Take(5), oldest.Messages.Select(message => message.MessageId));

        MessagePage after = await _test.LoadAsync(_test.Ben, after: all[1]);
        Assert.True(after.HasMore);
        Assert.Equal(all.Skip(2).Take(50), after.Messages.Select(message => message.MessageId));
    }

    [Fact]
    public async Task Pins_AreListedAndLimited()
    {
        AccountId moderator = await _test.AddModeratorAsync("Mia");
        ulong message = await _test.SendAsync(_test.Anna, "Rules");

        Assert.Equal(ErrorCode.NotAllowed, (await PinAsync(_test.Anna, message, isPinned: true)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await PinAsync(moderator, message, isPinned: true)).Error);
        var load = new Request { LoadPins = new LoadPinsRequest { ChannelId = _test.Channel } };
        Reply pins = await _test.Servers.SucceedAsync(_test.Ben, load.Clone());
        Assert.True(Assert.Single(pins.MessagePage.Messages).IsPinned);

        for (int i = 1; i < 50; i++)
        {
            ulong other = await _test.SendAsync(_test.Anna, "x");
            Assert.Equal(ErrorCode.Unspecified, (await PinAsync(moderator, other, isPinned: true)).Error);
        }

        ulong oneTooMany = await _test.SendAsync(_test.Anna, "x");
        Assert.Equal(ErrorCode.TooMany, (await PinAsync(moderator, oneTooMany, isPinned: true)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await PinAsync(moderator, message, isPinned: false)).Error);
        Assert.Equal(ErrorCode.Unspecified, (await PinAsync(moderator, oneTooMany, isPinned: true)).Error);
    }

    [Fact]
    public async Task TimeOut_LetsReadButNotWrite()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Grr");
        var timeOut = new TimeOutMemberRequest
        {
            AccountId = (ulong)_test.Anna.Value,
            Seconds = 60,
            Reason = "Calm down",
        };
        await _test.Servers.SucceedAsync(_test.Owner, new Request { TimeOutMember = timeOut });

        Assert.Single((await _test.LoadAsync(_test.Anna)).Messages);
        Assert.Equal(ErrorCode.NotAllowed, await _test.Servers.FailAsync(_test.Anna, _test.Write("x")));
        Assert.Equal(ErrorCode.NotAllowed, (await _test.EditAsync(_test.Anna, message, "x")).Error);
        Assert.Equal(ErrorCode.NotAllowed, (await _test.ReactAsync(_test.Anna, message, "👍")).Error);
        Assert.Equal(ErrorCode.Unspecified, (await _test.DeleteAsync(_test.Anna, message)).Error);

        _test.Servers.Accounts.Clock.Now += TimeSpan.FromSeconds(60);
        await _test.SendAsync(_test.Anna, "Sorry");
    }

    [Fact]
    public async Task Send_TakesAsManyCharactersAsTheServerChooses()
    {
        ulong old = await _test.SendAsync(_test.Anna, new string('a', 4000));
        await _test.ChangeSettingAsync(ServerSetting.MessageCharacters, 100);

        // Everyone who writes learns it, not only who can see the settings.
        Assert.Equal(100u, (await _test.Servers.LoadAsync(_test.Anna)).Server.LongestMessage);
        await _test.SendAsync(_test.Anna, new string('a', 100));
        Request tooLong = _test.Write(new string('a', 101));
        Assert.Equal(ErrorCode.InvalidText, await _test.Servers.FailAsync(_test.Anna, tooLong));
        Assert.Equal(ErrorCode.InvalidText, (await _test.EditAsync(_test.Anna, old, new string('b', 101))).Error);
        Assert.Equal(4000, (await _test.ReadAsync(_test.Ben, old)).Text.Length);

        await _test.ChangeSettingAsync(ServerSetting.MessageCharacters, 10_000);
        await _test.SendAsync(_test.Anna, new string('€', 10_000));
        var tooMuch = new ChangeSettingRequest { Setting = ServerSetting.MessageCharacters, Value = 10_001 };
        Assert.Equal(
            ErrorCode.OutsideLimits,
            await _test.Servers.FailAsync(_test.Owner, new Request { ChangeSetting = tooMuch }));
    }

    [Fact]
    public async Task Pins_HaveTheLimitOfTheServerAndComeInPages()
    {
        AccountId moderator = await _test.AddModeratorAsync("Mia");
        await _test.ChangeSettingAsync(ServerSetting.Pins, 60);
        for (int i = 0; i < 60; i++)
        {
            await PinAsync(moderator, await _test.SendAsync(_test.Anna, $"{i}"), isPinned: true);
        }

        ulong oneTooMany = await _test.SendAsync(_test.Anna, "x");
        Assert.Equal(ErrorCode.TooMany, (await PinAsync(moderator, oneTooMany, isPinned: true)).Error);

        var load = new LoadPinsRequest { ChannelId = _test.Channel };
        Reply first = await _test.Servers.SucceedAsync(_test.Ben, new Request { LoadPins = load.Clone() });
        load.BeforeMessageId = first.MessagePage.Messages[^1].MessageId;
        Reply second = await _test.Servers.SucceedAsync(_test.Ben, new Request { LoadPins = load });
        Assert.Equal((50, true), (first.MessagePage.Messages.Count, first.MessagePage.HasMore));
        Assert.Equal((10, false), (second.MessagePage.Messages.Count, second.MessagePage.HasMore));

        // What is pinned stays when the limit becomes lower.
        await _test.ChangeSettingAsync(ServerSetting.Pins, 0);
        Reply after = await _test.Servers.SucceedAsync(_test.Ben, new Request { LoadPins = load });
        Assert.Equal(10, after.MessagePage.Messages.Count);
    }

    private Task<Reply> PinAsync(AccountId account, ulong message, bool isPinned)
    {
        var pin = new PinMessageRequest { MessageId = message, IsPinned = isPinned };
        return _test.Servers.AskAsync(account, new Request { PinMessage = pin });
    }
}
