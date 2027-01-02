using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>Passes on what is never stored: who is typing, and what someone has read on another device.</summary>
internal sealed class LiveSignals
{
    private readonly Database _database;
    private readonly LiveConnections _connections;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public LiveSignals(
        Database database,
        LiveConnections connections,
        Permissions permissions,
        TimeProvider time)
    {
        _database = database;
        _connections = connections;
        _permissions = permissions;
        _time = time;
    }

    /// <summary>
    /// Shows others that someone is typing. Nothing happens if the person could not write there, because a signal has
    /// no answer.
    /// </summary>
    public async Task ShowTypingAsync(AccountId account, Typing typing, CancellationToken cancellationToken)
    {
        if (!ServerId.TryRead(typing.ServerId.Span, out ServerId server))
        {
            return;
        }

        IReadOnlySet<AccountId> connected = _connections.ListAccounts();
        List<AccountId> readers = await _database.ReadAsync(
            connection => FindReaders(connection, server, account, typing, connected),
            cancellationToken);
        var signal = new Typing
        {
            ServerId = typing.ServerId,
            ChannelId = typing.ChannelId,
            ThreadId = typing.ThreadId,
            AccountId = (ulong)account.Value,
        };
        _connections.Send(readers, Finish(new NodeSignal { Typing = signal }));
    }

    /// <summary>Tells the other devices of the same account what was read on this one.</summary>
    public void MoveReadMarker(LiveConnection origin, Request request)
    {
        MarkReadRequest read = request.MarkRead;
        var moved = new ReadMarkerMoved
        {
            ServerId = request.ServerId,
            Marker = new ReadMarker
            {
                ChannelId = read.ChannelId,
                ThreadId = read.ThreadId,
                MessageId = read.MessageId,
            },
        };
        _connections.Send([origin.Session.Account], Finish(new NodeSignal { ReadMarkerMoved = moved }), except: origin);
    }

    private static byte[] Finish(NodeSignal signal)
    {
        return new NodeMessage { Signal = signal }.ToByteArray();
    }

    /// <summary>
    /// Returns everyone else who is connected and can read the place, or nobody if it is not allowed.
    /// </summary>
    private List<AccountId> FindReaders(
        SqliteConnection connection,
        ServerId id,
        AccountId account,
        Typing typing,
        IReadOnlySet<AccountId> connected)
    {
        long channel = (long)typing.ChannelId;
        if (ServerStore.Find(connection, id) is not { IsDeleted: false, IsSuspended: false } server
            || _permissions.Find(connection, server.Number, account) is not MemberAccess access
            || !access.CanRead(channel)
            || !access.CanInChannel(
                channel,
                Permission.Messages,
                PermissionLevels.MessagesSend,
                _time.GetUtcNow())
            || (typing.ThreadId != 0
                && ThreadStore.Find(connection, server.Number, (long)typing.ThreadId)?.Channel != channel))
        {
            return [];
        }

        return
        [
            .. _permissions.ListMembers(connection, server.Number)
                .Where(member => member != account
                    && connected.Contains(member)
                    && _permissions.Find(connection, server.Number, member)!.CanRead(channel)),
        ];
    }
}
