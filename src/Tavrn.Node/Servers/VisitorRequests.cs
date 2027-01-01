using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Events;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Content = Tavrn.Protocol.Messages.Request.ContentOneofCase;

namespace Tavrn.Node.Servers;

/// <summary>Answers what people can ask without being a member: finding, creating and joining Servers.</summary>
internal sealed class VisitorRequests
{
    private readonly Database _database;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public VisitorRequests(Database database, Permissions permissions, TimeProvider time)
    {
        _database = database;
        _permissions = permissions;
        _time = time;
    }

    /// <returns>The reply, or nothing if the request is another one.</returns>
    /// <exception cref="RefusedException">The request is not possible.</exception>
    public async Task<Reply?> TryAnswerAsync(AccountId account, Request request, CancellationToken cancellationToken)
    {
        return request.ContentCase switch
        {
            Content.CreateServer => await ChangeAsync(account, request, Create, cancellationToken),
            Content.JoinServer => await ChangeAsync(account, request, Join, cancellationToken),
            Content.ListServers => await _database.ReadAsync(
                connection => Joining.List(connection, account, request.ListServers),
                cancellationToken),
            Content.PreviewServer => await _database.ReadAsync(
                connection => Joining.Preview(
                    connection,
                    account,
                    ServerRequests.ReadServerId(request),
                    request.PreviewServer.InviteCode,
                    GetNow()),
                cancellationToken),
            _ => null,
        };
    }

    private Reply Create(SqliteConnection connection, AccountId account, Request request, long? repeated)
    {
        ServerNumber server = repeated is long known
            ? new ServerNumber(known)
            : ServerCreation.Create(connection, account, request.CreateServer, GetNow());
        if (repeated is null && ActionId.TryRead(request.ActionId, out ActionId? action))
        {
            HandledActions.Add(connection, account, action.Value, server.Value, _time.GetUtcNow());
        }

        // An action ID that was used for something else must not lead to the Server of someone else.
        ServerRow? row = ServerStore.Read(connection, server);
        ServerContext.Require(
            row is not null && MemberStore.IsMember(connection, server, account),
            ErrorCode.NotFound);
        return new Reply { CreatedServerId = ByteString.CopyFrom(row!.Id.ToByteArray()) };
    }

    private Reply Join(SqliteConnection connection, AccountId account, Request request, long? repeated)
    {
        if (repeated is long known)
        {
            // Whoever had to wait may be in by now, so the answer is how things are at this moment.
            var number = new ServerNumber(known);
            ServerRow? joined = ServerStore.Read(connection, number);
            bool isMember = MemberStore.IsMember(connection, number, account);
            ServerContext.Require(
                joined is not null && (isMember || JoinStore.HasApplied(connection, number, account)),
                ErrorCode.NotFound);
            return Describe(joined!, isWaiting: !isMember);
        }

        (ServerRow server, bool isWaiting) = Joining.Join(
            connection,
            _permissions,
            account,
            ServerRequests.ReadServerId(request),
            request.JoinServer,
            GetNow());
        if (ActionId.TryRead(request.ActionId, out ActionId? action))
        {
            HandledActions.Add(connection, account, action.Value, server.Number.Value, _time.GetUtcNow());
        }

        return Describe(server, isWaiting);
    }

    private static Reply Describe(ServerRow server, bool isWaiting)
    {
        var result = new JoinResult { ServerId = ByteString.CopyFrom(server.Id.ToByteArray()), IsWaiting = isWaiting };
        return new Reply { JoinResult = result };
    }

    /// <summary>Makes a change that does not need a membership. The change remembers the action ID itself.</summary>
    private async Task<Reply> ChangeAsync(
        AccountId account,
        Request request,
        Func<SqliteConnection, AccountId, Request, long?, Reply> change,
        CancellationToken cancellationToken)
    {
        ServerContext.Require(ActionId.TryRead(request.ActionId, out ActionId? action), ErrorCode.InvalidRequest);
        return await _database.WriteAsync(
            connection => change(
                connection,
                account,
                request,
                HandledActions.Find(connection, account, action!.Value)),
            cancellationToken);
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
