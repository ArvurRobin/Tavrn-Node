using System.Buffers.Binary;
using System.Collections.Frozen;
using Google.Protobuf;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Chat;
using Tavrn.Node.Events;
using Tavrn.Node.Reports;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;
using Content = Tavrn.Protocol.Messages.Request.ContentOneofCase;

namespace Tavrn.Node.Servers;

/// <summary>
/// The only way to the Servers for members. It finds the Server and checks that the account is a member, before
/// anything else happens. Whoever is none gets the same answer as for a Server that does not exist.
/// </summary>
internal sealed class ServerRequests
{
    /// <summary>What members can ask for, and how it is answered.</summary>
    private static readonly FrozenDictionary<Content, Route> s_routes = CreateRoutes().ToFrozenDictionary();

    private readonly Database _database;
    private readonly ServerServices _services;
    private readonly TimeProvider _time;

    public ServerRequests(Database database, ServerServices services, TimeProvider time)
    {
        _database = database;
        _services = services;
        _time = time;
    }

    /// <summary>Answers a request about Servers.</summary>
    /// <returns>The reply, or nothing if the request is not about Servers.</returns>
    public async Task<Reply?> TryAnswerAsync(AccountId account, Request request, CancellationToken cancellationToken)
    {
        try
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
                        ReadServerId(request),
                        request.PreviewServer.InviteCode,
                        GetNow()),
                    cancellationToken),
                _ => await TryAnswerMemberAsync(account, request, cancellationToken),
            };
        }
        catch (RefusedException refusal)
        {
            return refusal.ToReply();
        }
    }

    private static ServerId? ReadServerId(Request request)
    {
        return ServerId.TryRead(request.ServerId.Span, out ServerId id) ? id : null;
    }

    private static Dictionary<Content, Route> CreateRoutes()
    {
        return new Dictionary<Content, Route>
        {
            // These also work while the Server is suspended.
            [Content.LoadServer] = Route.Read((context, _) => ServerActions.Load(context), worksSuspended: true),
            [Content.LeaveServer] =
                Route.Change((context, request) => Joining.Leave(context, request.LeaveServer), worksSuspended: true),
            [Content.DeleteServer] = Route.Change((context, _) => ServerActions.Delete(context), worksSuspended: true),
            [Content.RestoreServer] =
                Route.Change((context, _) => ServerActions.Restore(context), worksSuspended: true, worksDeleted: true),

            [Content.ChangeServer] =
                Route.Change((context, request) => ServerActions.Change(context, request.ChangeServer)),
            [Content.HandOverServer] =
                Route.Change((context, request) => ServerActions.HandOver(context, request.HandOverServer)),
            [Content.ReadSettings] = Route.Read((context, _) => ServerActions.ReadSettings(context)),
            [Content.ChangeSetting] =
                Route.Change((context, request) => ServerActions.ChangeSetting(context, request.ChangeSetting)),
            [Content.ReadActionLog] =
                Route.Read((context, request) => ServerActions.ReadLog(context, request.ReadActionLog)),

            [Content.CreateInvite] = Route.Change(CreateInvite, answersRepeats: true),
            [Content.ListInvites] = Route.Read((context, _) => Joining.ListInvites(context)),
            [Content.CancelInvite] =
                Route.Change((context, request) => Joining.CancelInvite(context, request.CancelInvite)),
            [Content.ListApplications] = Route.Read((context, _) => Joining.ListApplications(context)),
            [Content.AnswerApplication] =
                Route.Change((context, request) => Joining.AnswerApplication(context, request.AnswerApplication)),

            [Content.CreateChannel] =
                Route.Change((context, request) => ChannelActions.Create(context, request.CreateChannel)),
            [Content.ChangeChannel] =
                Route.Change((context, request) => ChannelActions.Change(context, request.ChangeChannel)),
            [Content.DeleteChannel] =
                Route.Change((context, request) => ChannelActions.Delete(context, request.DeleteChannel)),
            [Content.CreateCategory] =
                Route.Change((context, request) => ChannelActions.CreateCategory(context, request.CreateCategory)),
            [Content.ChangeCategory] =
                Route.Change((context, request) => ChannelActions.ChangeCategory(context, request.ChangeCategory)),
            [Content.DeleteCategory] =
                Route.Change((context, request) => ChannelActions.DeleteCategory(context, request.DeleteCategory)),
            [Content.ListChannelRules] =
                Route.Read((context, request) => ChannelActions.ListRules(context, request.ListChannelRules)),
            [Content.SetChannelRule] =
                Route.Change((context, request) => ChannelActions.SetRule(context, request.SetChannelRule)),

            [Content.CreateRole] = Route.Change((context, request) => RoleActions.Create(context, request.CreateRole)),
            [Content.ChangeRole] = Route.Change((context, request) => RoleActions.Change(context, request.ChangeRole)),
            [Content.DeleteRole] = Route.Change((context, request) => RoleActions.Delete(context, request.DeleteRole)),
            [Content.CreateGroup] =
                Route.Change((context, request) => RoleActions.CreateGroup(context, request.CreateGroup)),
            [Content.ChangeGroup] =
                Route.Change((context, request) => RoleActions.ChangeGroup(context, request.ChangeGroup)),
            [Content.DeleteGroup] =
                Route.Change((context, request) => RoleActions.DeleteGroup(context, request.DeleteGroup)),

            [Content.ListMembers] = Route.Read((context, request) => MemberActions.List(context, request.ListMembers)),
            [Content.SetMemberRole] =
                Route.Change((context, request) => MemberActions.SetRole(context, request.SetMemberRole)),
            [Content.SetGroupMember] =
                Route.Change((context, request) => MemberActions.SetGroup(context, request.SetGroupMember)),
            [Content.RemoveMember] =
                Route.Change((context, request) => MemberActions.Remove(context, request.RemoveMember)),
            [Content.TimeOutMember] =
                Route.Change((context, request) => MemberActions.TimeOut(context, request.TimeOutMember)),
            [Content.BanMember] = Route.Change((context, request) => MemberActions.Ban(context, request.BanMember)),
            [Content.LiftBan] = Route.Change((context, request) => MemberActions.LiftBan(context, request.LiftBan)),
            [Content.ListBans] = Route.Read((context, _) => MemberActions.ListBans(context)),

            [Content.SendMessage] =
                Route.Change((context, request) => MessageActions.Send(context, request.SendMessage)),
            [Content.EditMessage] =
                Route.Change((context, request) => MessageActions.Edit(context, request.EditMessage)),
            [Content.DeleteMessage] =
                Route.Change((context, request) => MessageActions.Delete(context, request.DeleteMessage)),
            [Content.LoadMessages] =
                Route.Read((context, request) => MessageActions.Load(context, request.LoadMessages)),
            [Content.SearchMessages] =
                Route.Read((context, request) => SearchActions.Search(context, request.SearchMessages)),
            [Content.PinMessage] = Route.Change((context, request) => MessageActions.Pin(context, request.PinMessage)),
            [Content.LoadPins] = Route.Read((context, request) => MessageActions.LoadPins(context, request.LoadPins)),
            [Content.React] = Route.Change((context, request) => ReactionActions.React(context, request.React)),
            [Content.ListReactions] =
                Route.Read((context, request) => ReactionActions.List(context, request.ListReactions)),
            [Content.Vote] = Route.Change((context, request) => PollActions.Vote(context, request.Vote)),
            [Content.ClosePoll] = Route.Change((context, request) => PollActions.Close(context, request.ClosePoll)),

            [Content.StartThread] =
                Route.Change((context, request) => ThreadActions.Start(context, request.StartThread)),
            [Content.RenameThread] =
                Route.Change((context, request) => ThreadActions.Rename(context, request.RenameThread)),
            [Content.DeleteThread] =
                Route.Change((context, request) => ThreadActions.Delete(context, request.DeleteThread)),
            [Content.ListThreads] =
                Route.Read((context, request) => ThreadActions.List(context, request.ListThreads)),

            [Content.ListOnline] = Route.Read((context, _) => MemberActions.ListOnline(context)),
            [Content.MarkRead] =
                Route.Repeatable((context, request) => ReadMarkerActions.MarkRead(context, request.MarkRead)),
            [Content.LoadUnread] = Route.Read((context, _) => ReadMarkerActions.LoadUnread(context)),

            [Content.Report] = Route.Change((context, request) => ReportActions.Add(context, request.Report)),
            [Content.ListReports] =
                Route.Read((context, request) => ReportActions.List(context, request.ListReports)),
            [Content.DecideReport] =
                Route.Change((context, request) => ReportActions.Decide(context, request.DecideReport)),
        };
    }

    /// <summary>The code of a repeated request was never stored, so this has to create another one.</summary>
    private static Reply CreateInvite(ServerContext context, Request request)
    {
        ActionId.TryRead(request.ActionId, out ActionId? action);
        long? repeated = HandledActions.Find(context.Connection, context.Account, action!.Value);
        return Joining.CreateInvite(context, request.CreateInvite, repeated);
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
            _services.Permissions,
            account,
            ReadServerId(request),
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

    private async Task<Reply?> TryAnswerMemberAsync(
        AccountId account,
        Request request,
        CancellationToken cancellationToken)
    {
        if (!s_routes.TryGetValue(request.ContentCase, out Route? route))
        {
            return null;
        }

        if (!route.IsChange)
        {
            return await _database.ReadAsync(
                connection => route.Answer(CreateContext(connection, account, request, route), request),
                cancellationToken);
        }

        if (route.IsRepeatable)
        {
            return await _database.WriteAsync(
                FindSource(request),
                connection => route.Answer(CreateContext(connection, account, request, route), request),
                cancellationToken);
        }

        ServerContext.Require(ActionId.TryRead(request.ActionId, out ActionId? action), ErrorCode.InvalidRequest);
        CountMessage(account, request.ContentCase);
        return await _database.WriteAsync(
            FindSource(request),
            connection => Change(connection, account, request, route, action!.Value),
            cancellationToken);
    }

    /// <summary>
    /// Counts a message for the limit of its author. This happens before the request waits for the database, so that
    /// nobody can fill the queue.
    /// </summary>
    private void CountMessage(AccountId account, Content content)
    {
        if (content is not (Content.SendMessage or Content.EditMessage or Content.StartThread))
        {
            return;
        }

        TimeSpan wait = _services.Limits.Count(account);
        if (wait > TimeSpan.Zero)
        {
            throw new RefusedException(ErrorCode.TryAgain, wait);
        }
    }

    /// <summary>
    /// Returns a number for the Server, so that the database takes the changes of each Server in turn. A part of its
    /// random ID is enough: if two Servers ever had the same number, they would only share their turn.
    /// </summary>
    private static long FindSource(Request request)
    {
        ReadOnlySpan<byte> id = request.ServerId.Span;
        return id.Length < sizeof(long) ? 0 : BinaryPrimitives.ReadInt64LittleEndian(id);
    }

    private Reply Change(
        SqliteConnection connection,
        AccountId account,
        Request request,
        Route route,
        ActionId action)
    {
        long? repeated = HandledActions.Find(connection, account, action);
        if (repeated is long outcome && !route.AnswersRepeats)
        {
            // Done before, but the answer got lost. Checking again would be wrong: whoever has left a Server is no
            // longer a member when the same request comes again.
            return outcome == 0 ? new Reply() : new Reply { CreatedId = (ulong)outcome };
        }

        ServerContext context = CreateContext(connection, account, request, route);
        Reply reply = route.Answer(context, request);
        if (repeated is null)
        {
            HandledActions.Add(connection, account, action, FindCreated(reply), context.Time);
        }

        return reply;
    }

    private static long FindCreated(Reply reply)
    {
        return reply.ContentCase switch
        {
            Reply.ContentOneofCase.CreatedId => (long)reply.CreatedId,
            Reply.ContentOneofCase.CreatedInvite => (long)reply.CreatedInvite.InviteId,
            _ => 0,
        };
    }

    private ServerContext CreateContext(
        SqliteConnection connection,
        AccountId account,
        Request request,
        Route route)
    {
        ServerRow? server = ReadServerId(request) is ServerId id ? ServerStore.Find(connection, id) : null;
        MemberAccess? access = server is null ? null : _services.Permissions.Find(connection, server.Number, account);
        ServerContext.Require(access is not null, ErrorCode.NotFound);

        // For everyone except its Owner, a deleted Server no longer exists.
        bool isInReach = !server!.IsDeleted
            || (route.WorksDeleted && access!.IsOwner && !server.IsDeletedByNodeAdmin);
        ServerContext.Require(isInReach, ErrorCode.NotFound);
        ServerContext.Require(!server.IsSuspended || route.WorksSuspended, ErrorCode.ServerSuspended);
        return new ServerContext(connection, server, access!, _services, _time.GetUtcNow());
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }

    /// <summary>How one kind of request is answered.</summary>
    private sealed record Route(Func<ServerContext, Request, Reply> Answer, bool IsChange)
    {
        public bool WorksSuspended { get; private init; }

        public bool WorksDeleted { get; private init; }

        public bool AnswersRepeats { get; private init; }

        public bool IsRepeatable { get; private init; }

        public static Route Read(Func<ServerContext, Request, Reply> answer, bool worksSuspended = false)
        {
            return new Route(answer, IsChange: false) { WorksSuspended = worksSuspended };
        }

        /// <summary>A change that does no harm when it is made again, so nobody has to remember it.</summary>
        public static Route Repeatable(Func<ServerContext, Request, Reply> answer)
        {
            return new Route(answer, IsChange: true) { IsRepeatable = true };
        }

        /// <param name="answer">Makes the change.</param>
        /// <param name="worksSuspended">Whether it is possible while the Server is suspended.</param>
        /// <param name="worksDeleted">Whether the Owner can do it while the Server is in the archive.</param>
        /// <param name="answersRepeats">Whether it also handles requests that come again itself.</param>
        public static Route Change(
            Func<ServerContext, Request, Reply> answer,
            bool worksSuspended = false,
            bool worksDeleted = false,
            bool answersRepeats = false)
        {
            return new Route(answer, IsChange: true)
            {
                WorksSuspended = worksSuspended,
                WorksDeleted = worksDeleted,
                AnswersRepeats = answersRepeats,
            };
        }
    }
}
