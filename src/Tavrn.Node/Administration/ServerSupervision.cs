using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Events;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>
/// What Node Admins do with a single Server. They see neither the channels nor the messages, unless they join like
/// everyone else. Everything here needs a reason, and appears in the log of the Node and in that of the Server.
/// </summary>
internal sealed class ServerSupervision
{
    private readonly Database _database;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public ServerSupervision(Database database, Permissions permissions, TimeProvider time)
    {
        _database = database;
        _permissions = permissions;
        _time = time;
    }

    /// <summary>Gives a single Server another limit, or the same as all others.</summary>
    public async Task<AdministrationError> SaveLimitAsync(
        AccountId nodeAdmin,
        ServerLimitRequest request,
        CancellationToken cancellationToken)
    {
        var setting = (ServerSetting)request.Setting;
        bool isAllowed = SettingRules.IsKnown(setting)
            && (request.Highest is not long highest || SettingRules.IsAllowedLimit(setting, highest));
        if (!isAllowed)
        {
            return AdministrationError.InvalidServerLimit;
        }

        return await ChangeServerAsync(
            request.ServerId,
            new ActionEntry(
                LoggedAction.ServerLimitChanged,
                nodeAdmin,
                Subject: request.Highest is null ? $"{setting}: as on the Node" : $"{setting}: {request.Highest}",
                Reason: request.Reason),
            (connection, server) =>
            {
                SettingStore.SetLimit(connection, server.Number, setting, request.Highest);
                if (setting == ServerSetting.MessageCharacters)
                {
                    EventLog.AddForServer(connection, EventKind.ServerChanged, server.Number);
                }

                return AccountActionError.None;
            },
            cancellationToken);
    }

    /// <summary>Closes a Server. Its members still see it, and its Admins see the reason.</summary>
    public Task<AdministrationError> SuspendAsync(
        AccountId nodeAdmin,
        ServerActionRequest request,
        CancellationToken cancellationToken)
    {
        return ChangeStateAsync(
            LoggedAction.ServerSuspended,
            nodeAdmin,
            request,
            server => !server.IsSuspended,
            (connection, server) => ServerStore.Suspend(
                connection,
                server.Number,
                EnteredText.TidyReason(request.Reason)!,
                GetNow()),
            cancellationToken);
    }

    public Task<AdministrationError> LiftSuspensionAsync(
        AccountId nodeAdmin,
        ServerActionRequest request,
        CancellationToken cancellationToken)
    {
        return ChangeStateAsync(
            LoggedAction.ServerSuspensionLifted,
            nodeAdmin,
            request,
            server => server.IsSuspended,
            (connection, server) => ServerStore.LiftSuspension(connection, server.Number),
            cancellationToken);
    }

    /// <summary>Moves a Server into the archive. Its Owner cannot restore it from there.</summary>
    public Task<AdministrationError> DeleteAsync(
        AccountId nodeAdmin,
        ServerActionRequest request,
        CancellationToken cancellationToken)
    {
        return ChangeStateAsync(
            LoggedAction.ServerDeleted,
            nodeAdmin,
            request,
            server => !server.IsDeleted,
            (connection, server) =>
                ServerStore.Archive(connection, server.Number, isByNodeAdmin: true, GetNow()),
            cancellationToken);
    }

    /// <summary>Brings a Server back from the archive, whoever has deleted it.</summary>
    public Task<AdministrationError> RestoreAsync(
        AccountId nodeAdmin,
        ServerActionRequest request,
        CancellationToken cancellationToken)
    {
        return ChangeStateAsync(
            LoggedAction.ServerRestored,
            nodeAdmin,
            request,
            server => server.IsDeleted && !server.IsExpired(_time.GetUtcNow()),
            (connection, server) => ServerStore.Restore(connection, server.Number),
            cancellationToken);
    }

    /// <summary>Makes another member the Owner, for example because the old one never comes back.</summary>
    public async Task<AdministrationError> NameOwnerAsync(
        AccountId nodeAdmin,
        NameOwnerRequest request,
        CancellationToken cancellationToken)
    {
        AccountId? newOwner = await _database.ReadAsync(
            connection => AccountStore.FindByUsername(connection, request.Username),
            cancellationToken);
        if (newOwner is not AccountId known)
        {
            return AdministrationError.NotAMember;
        }

        return await ChangeServerAsync(
            request.ServerId,
            new ActionEntry(LoggedAction.ServerHandedOver, nodeAdmin, Account: known, Reason: request.Reason),
            (connection, server) =>
            {
                if (MemberStore.Find(connection, server.Number, known, GetNow()) is null)
                {
                    return AccountActionError.NotAMember;
                }

                ServerActions.SetOwner(connection, _permissions, server.Number, known);
                return AccountActionError.None;
            },
            cancellationToken);
    }

    /// <summary>Opens or closes a Server, if it is not in that state already.</summary>
    private async Task<AdministrationError> ChangeStateAsync(
        LoggedAction action,
        AccountId nodeAdmin,
        ServerActionRequest request,
        Func<ServerRow, bool> isPossible,
        Action<SqliteConnection, ServerRow> change,
        CancellationToken cancellationToken)
    {
        return await ChangeServerAsync(
            request.ServerId,
            new ActionEntry(action, nodeAdmin, Reason: request.Reason),
            (connection, server) =>
            {
                if (!isPossible(server))
                {
                    return AccountActionError.NotFound;
                }

                change(connection, server);
                EventLog.AddForServer(connection, EventKind.ServerChanged, server.Number);
                return AccountActionError.None;
            },
            cancellationToken);
    }

    /// <summary>Changes one Server and writes it into both logs.</summary>
    private async Task<AdministrationError> ChangeServerAsync(
        string serverId,
        ActionEntry entry,
        Func<SqliteConnection, ServerRow, AccountActionError> change,
        CancellationToken cancellationToken)
    {
        if (!ServerId.TryParse(serverId, out ServerId id))
        {
            return AdministrationError.NotFound;
        }

        if (EnteredText.TidyReason(entry.Reason) is not string reason)
        {
            return AdministrationError.InvalidReason;
        }

        ActionEntry forServer = entry with { Reason = reason, IsByNodeAdmin = true };
        AccountActionError error = await _database.WriteAsync(
            connection =>
            {
                if (!AccountStore.IsNodeAdmin(connection, entry.Actor))
                {
                    return AccountActionError.NotAllowed;
                }

                ServerRow? server = ServerStore.Find(connection, id);
                AccountActionError error = server is null ? AccountActionError.NotFound : change(connection, server);
                if (error == AccountActionError.None)
                {
                    // The log of the Node has to say which Server it was.
                    string subject = entry.Subject == "" ? server!.Name : $"{server!.Name}, {entry.Subject}";
                    connection.LogForNode(forServer with { Subject = subject }, _time);
                    ActionLogStore.Add(connection, server.Number, forServer, GetNow());
                }

                return error;
            },
            cancellationToken);
        return AdministrationProblem.From(error).Error;
    }

    private long GetNow()
    {
        return _time.GetUtcNow().ToUnixTimeMilliseconds();
    }
}
