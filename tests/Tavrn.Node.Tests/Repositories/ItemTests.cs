using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Files;
using Tavrn.Node.Tests.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Repositories;

/// <summary>Stickers, GIFs and custom emojis, also those of other Servers on the Node.</summary>
public sealed class ItemTests : IAsyncLifetime
{
    private readonly TestFiles _test = new();

    // Anna is a member of both Servers, and Ben only of the Tavern.
    private ByteString _inn = ByteString.Empty;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestServers Servers => _test.Chat.Servers;

    private AccountId Owner => _test.Chat.Owner;

    private AccountId Anna => _test.Chat.Anna;

    private AccountId Ben => _test.Chat.Ben;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _inn = await Servers.CreateServerAsync(Anna, "Inn");
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Sticker_IsListedAndShownInMessages()
    {
        byte[] picture = Pictures.Png(200, 150);
        ulong id = await _test.AddItemAsync(Owner, ItemKind.Sticker, "Big wave", picture);

        RepositoryItem item = Assert.Single(await ListAsync(Ben, ItemKind.Sticker));
        ulong message = await UseAsync(Ben, id);

        Assert.Equal((id, "Big wave", "image/png", 200u, 150u), Describe(item));
        Assert.Equal((ulong)Owner.Value, item.AddedById);
        Assert.Empty(await ListAsync(Ben, ItemKind.Gif));
        Assert.Equal(item, (await _test.Chat.ReadAsync(Anna, message)).Item.Item);
        Assert.Equal(picture, (await _test.LoadItemAsync(Ben, id)).Content);
        Assert.Equal(picture.Length, await _test.ReadStoredBytesAsync());
    }

    [Fact]
    public async Task Gif_IsSentLikeASticker()
    {
        ulong id = await _test.AddItemAsync(Owner, ItemKind.Gif, "Dance", Pictures.Gif(300, 200));

        ulong message = await UseAsync(Ben, id);

        Assert.Equal(ItemKind.Gif, (await _test.Chat.ReadAsync(Anna, message)).Item.Item.Kind);
    }

    [Fact]
    public async Task Removed_LeavesAPlaceholder()
    {
        ulong id = await _test.AddItemAsync(Owner, ItemKind.Sticker, "wave", Pictures.Png());
        ulong message = await UseAsync(Ben, id);

        await RemoveAsync(Owner, id);

        MessageItem shown = (await _test.Chat.ReadAsync(Ben, message)).Item;
        Assert.Equal((id, null), (shown.ItemId, shown.Item));
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Ben, _test.Write([], item: id)));
        await Assert.ThrowsAsync<RefusedException>(() => _test.LoadItemAsync(Ben, id));
        await _test.Cleaner.RunOnceAsync(TestEnd);
        Assert.Equal(0, _test.CountFiles());
    }

    [Fact]
    public async Task Names_AreUniquePerKindAndFollowTheRules()
    {
        await _test.AddItemAsync(Owner, ItemKind.Sticker, "wave", Pictures.Png());
        await _test.AddItemAsync(Owner, ItemKind.Emoji, "wave", Pictures.Png(64, 64));

        ulong sticker = await Servers.AddUploadAsync(Owner, ItemKind.Sticker);
        ulong emoji = await Servers.AddUploadAsync(Owner, ItemKind.Emoji);
        Assert.Equal(ErrorCode.NameTaken, await FailToAddAsync(Owner, sticker, "WAVE"));
        Assert.Equal(ErrorCode.InvalidText, await FailToAddAsync(Owner, sticker, " "));
        Assert.Equal(ErrorCode.InvalidText, await FailToAddAsync(Owner, emoji, "two words"));
    }

    [Fact]
    public async Task Add_WithAnUploadForSomethingElseOrUnfinished_IsRefused()
    {
        ulong forMessage = await _test.UploadAsync(Owner, Pictures.Png());
        ulong unfinished = await _test.StartAsync(Owner, ItemKind.Sticker, size: 100);

        Assert.Equal(ErrorCode.InvalidRequest, await FailToAddAsync(Owner, forMessage, "wave"));
        Assert.Equal(ErrorCode.UploadIncomplete, await FailToAddAsync(Owner, unfinished, "wave"));

        // And the other way round.
        ulong forItem = await Servers.AddUploadAsync(Owner, ItemKind.Sticker);
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Owner, _test.Write([forItem])));
    }

    [Fact]
    public async Task Remove_IsAlsoPossibleForWhoeverHasAddedIt()
    {
        AccountId artist = await Servers.AddMemberAsync(
            "Artist",
            [TestServers.Level(Permission.Repositories, PermissionLevels.RepositoriesAdd)]);
        ulong own = await Servers.AddItemAsync(artist, ItemKind.Sticker, "own");
        ulong others = await Servers.AddItemAsync(Owner, ItemKind.Sticker, "others");

        await RemoveAsync(artist, own);
        Assert.Equal(
            ErrorCode.NotAllowed,
            await Servers.FailAsync(artist, new Request { RemoveItem = new RemoveItemRequest { ItemId = others } }));

        // The log only names what someone does with the things of others.
        Assert.DoesNotContain(await Servers.ReadLogAsync(), entry => entry.Action == LoggedAction.ItemRemoved);
        ulong another = await Servers.AddItemAsync(artist, ItemKind.Sticker, "another");
        await RemoveAsync(Owner, another);
        LogEntry entry = (await Servers.ReadLogAsync())[0];
        Assert.Equal((LoggedAction.ItemRemoved, "another"), (entry.Action, entry.Subject));
    }

    [Fact]
    public async Task ItemOfAnotherServer_CanBeUsedByItsMembersAndThenByAll()
    {
        ulong id = await AddToInnAsync(ItemKind.Sticker, "wave");

        // Ben knows neither the item nor the Inn, and learns nothing about either.
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Ben, _test.Write([], item: id)));
        await Assert.ThrowsAsync<RefusedException>(() => _test.LoadItemAsync(Ben, id));

        ulong message = await UseAsync(Anna, id);

        RepositoryItem shown = (await _test.Chat.ReadAsync(Ben, message)).Item.Item;
        Assert.Equal((true, 0ul), (shown.IsForeign, shown.AddedById));
        Assert.Equal(Pictures.Png(), (await _test.LoadItemAsync(Ben, id)).Content);
        Assert.Equal(id, Assert.Single(await ListAsync(Ben, ItemKind.Sticker, isForeign: true)).ItemId);
        Assert.Empty(await ListAsync(Ben, ItemKind.Sticker));
        await UseAsync(Ben, id);

        // It still belongs to the Inn alone, and takes only storage there.
        Assert.Equal(0, await _test.ReadStoredBytesAsync());
        Assert.Equal(
            ErrorCode.NotFound,
            await Servers.FailAsync(Owner, new Request { RemoveItem = new RemoveItemRequest { ItemId = id } }));
    }

    [Fact]
    public async Task ItemOfAnotherServer_CanBeHiddenAndShownAgain()
    {
        ulong id = await AddToInnAsync(ItemKind.Sticker, "wave");
        ulong message = await UseAsync(Anna, id);

        await HideAsync(id, isHidden: true);

        Assert.Null((await _test.Chat.ReadAsync(Ben, message)).Item.Item);
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Anna, _test.Write([], item: id)));
        await Assert.ThrowsAsync<RefusedException>(() => _test.LoadItemAsync(Ben, id));
        Assert.Empty(await ListAsync(Ben, ItemKind.Sticker, isForeign: true));
        Assert.True(Assert.Single(await ListAsync(Owner, ItemKind.Sticker, isForeign: true)).IsHidden);
        Assert.Equal(LoggedAction.ForeignItemHidden, (await Servers.ReadLogAsync())[0].Action);

        await HideAsync(id, isHidden: false);

        Assert.NotNull((await _test.Chat.ReadAsync(Ben, message)).Item.Item);
        Assert.Equal(LoggedAction.ForeignItemShown, (await Servers.ReadLogAsync())[0].Action);
    }

    [Theory]
    [InlineData("suspended_at")]
    [InlineData("deleted_at")]
    public async Task ItemOfAClosedServer_IsNotShownElsewhere(string column)
    {
        ulong id = await AddToInnAsync(ItemKind.Sticker, "wave");
        ulong message = await UseAsync(Anna, id);

        await _test.Accounts.RunAsync($"UPDATE servers SET {column} = 1 WHERE name = 'Inn'", TestEnd);

        Assert.Null((await _test.Chat.ReadAsync(Ben, message)).Item.Item);
        await Assert.ThrowsAsync<RefusedException>(() => _test.LoadItemAsync(Ben, id));
        Assert.Equal(ErrorCode.NotFound, await Servers.FailAsync(Anna, _test.Write([], item: id)));
    }

    [Fact]
    public async Task Emoji_InATextNeedsToExistAndIsNotedWhenForeign()
    {
        ulong id = await AddToInnAsync(ItemKind.Emoji, "party");

        // For Ben it is only text, because he cannot know it.
        await _test.Chat.SendAsync(Ben, $"<:party:{id}>");
        Assert.Empty(await ListAsync(Ben, ItemKind.Emoji, isForeign: true));

        await _test.Chat.SendAsync(Anna, $"Yes <:other:{id}>");
        Assert.Empty(await ListAsync(Ben, ItemKind.Emoji, isForeign: true));

        await _test.Chat.SendAsync(Anna, $"Yes <:party:{id}><:party:{id}>");
        Assert.Equal("party", Assert.Single(await ListAsync(Ben, ItemKind.Emoji, isForeign: true)).Name);
        Assert.Equal(ErrorCode.InvalidRequest, await Servers.FailAsync(Anna, _test.Write([], item: id)));
    }

    [Fact]
    public async Task Emoji_WorksAsAReactionAndCanBeTakenBackLater()
    {
        ulong id = await _test.AddItemAsync(Owner, ItemKind.Emoji, "party", Pictures.Png(64, 64));
        ulong message = await _test.Chat.SendAsync(Anna, "Done");
        string emoji = $"<:party:{id}>";

        await _test.Chat.ReactAsync(Ben, message, emoji);
        Reaction reaction = Assert.Single((await _test.Chat.ReadAsync(Anna, message)).Reactions);
        Assert.Equal((emoji, 1u), (reaction.Emoji, reaction.Count));
        Assert.Equal(ErrorCode.InvalidText, (await _test.Chat.ReactAsync(Ben, message, $"<:wrong:{id}>")).Error);
        Assert.Equal(ErrorCode.InvalidText, (await _test.Chat.ReactAsync(Ben, message, "<:party:1>")).Error);

        await RemoveAsync(Owner, id);
        Assert.Equal(ErrorCode.InvalidText, (await _test.Chat.ReactAsync(Anna, message, emoji)).Error);
        await _test.Chat.ReactAsync(Ben, message, emoji, isSet: false);
        Assert.Empty((await _test.Chat.ReadAsync(Anna, message)).Reactions);
    }

    [Fact]
    public async Task Expressions_AreRefusedWithoutThePermission()
    {
        ulong sticker = await _test.AddItemAsync(Owner, ItemKind.Sticker, "wave", Pictures.Png());
        ulong emoji = await _test.AddItemAsync(Owner, ItemKind.Emoji, "party", Pictures.Png(64, 64));
        var rule = new ChannelRule
        {
            RoleId = await Servers.FindRoleAsync(RoleKind.User),
            Levels = { TestServers.Level(Permission.Expressions, level: 0) },
        };
        await Servers.SetRuleAsync(_test.Chat.Channel, rule);

        Assert.Equal(ErrorCode.NotAllowed, await Servers.FailAsync(Ben, _test.Write([], item: sticker)));
        Assert.Equal(ErrorCode.NotAllowed, await Servers.FailAsync(Ben, _test.Write([], $"<:party:{emoji}>")));
        await _test.Chat.SendAsync(Ben, "<:party:1>");
    }

    [Fact]
    public async Task Items_OfSomeoneWhoLeavesWithAllMessages_AreRemoved()
    {
        PermissionLevel[] levels = [TestServers.Level(Permission.Repositories, PermissionLevels.RepositoriesAdd)];
        AccountId stays = await Servers.AddMemberAsync("Stays", levels);
        AccountId goes = await Servers.AddMemberAsync("Goes", levels);
        ulong kept = await Servers.AddItemAsync(stays, ItemKind.Sticker, "kept");
        await Servers.AddItemAsync(goes, ItemKind.Sticker, "gone");

        await Servers.SucceedAsync(stays, new Request { LeaveServer = new LeaveServerRequest() });
        var leave = new LeaveServerRequest { DeletesMessages = true };
        await Servers.SucceedAsync(goes, new Request { LeaveServer = leave });

        Assert.Equal(kept, Assert.Single(await ListAsync(Ben, ItemKind.Sticker)).ItemId);
    }

    [Fact]
    public async Task List_ComesInPages()
    {
        for (int i = 0; i < 3; i++)
        {
            await Servers.AddItemAsync(Owner, ItemKind.Sticker, $"item {i}");
        }

        IList<RepositoryItem> all = await ListAsync(Ben, ItemKind.Sticker);
        var next = new ListItemsRequest { Kind = ItemKind.Sticker, AfterItemId = all[0].ItemId };
        ItemList rest = (await Servers.SucceedAsync(Ben, new Request { ListItems = next })).ItemList;

        Assert.Equal(all.Skip(1), rest.Items);
        Assert.False(rest.HasMore);
        Assert.Equal(
            ErrorCode.InvalidRequest,
            await Servers.FailAsync(Ben, new Request { ListItems = new ListItemsRequest() }));
    }

    private static (ulong Id, string Name, string MediaType, uint Width, uint Height) Describe(RepositoryItem item)
    {
        return (item.ItemId, item.Name, item.MediaType, item.Width, item.Height);
    }

    private async Task<ulong> AddToInnAsync(ItemKind kind, string name)
    {
        byte[] picture = kind == ItemKind.Emoji ? Pictures.Png(64, 64) : Pictures.Png();
        return await _test.AddItemAsync(Anna, kind, name, picture, _inn);
    }

    private async Task<ulong> UseAsync(AccountId author, ulong item)
    {
        Reply reply = await Servers.SucceedAsync(author, _test.Write([], item: item));
        _test.Accounts.Clock.Now += TimeSpan.FromSeconds(2);
        return reply.CreatedId;
    }

    private async Task<IList<RepositoryItem>> ListAsync(AccountId reader, ItemKind kind, bool isForeign = false)
    {
        var list = new ListItemsRequest { Kind = kind, IsForeign = isForeign };
        return (await Servers.SucceedAsync(reader, new Request { ListItems = list })).ItemList.Items;
    }

    private Task<Reply> RemoveAsync(AccountId account, ulong item)
    {
        return Servers.SucceedAsync(
            account,
            new Request { RemoveItem = new RemoveItemRequest { ItemId = item } });
    }

    private Task<Reply> HideAsync(ulong item, bool isHidden)
    {
        var hide = new HideForeignItemRequest { ItemId = item, IsHidden = isHidden };
        return Servers.SucceedAsync(Owner, new Request { HideForeignItem = hide });
    }

    private async Task<ErrorCode> FailToAddAsync(AccountId account, ulong upload, string name)
    {
        var add = new AddItemRequest { UploadId = upload, Name = name };
        return await Servers.FailAsync(account, new Request { AddItem = add });
    }
}
