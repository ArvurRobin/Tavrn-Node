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
/// What Node Admins do with Servers. They see neither the channels nor the messages, unless they join like everyone
/// else. What they do with a single Server needs a reason, and appears in the log of the Node and in that of the
/// Server.
/// </summary>
internal sealed class ServerAdministration
{
    private const int MostListed = 50;
    private const int LogPage = 50;

    private readonly Database _database;
    private readonly Permissions _permissions;
    private readonly TimeProvider _time;

    public ServerAdministration(Database database, Permissions permissions, TimeProvider time)
    {
        _database = database;
        _permissions = permissions;
        _time = time;
    }

    public async Task<ServerAdministrationState> ReadAsync(CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(
            connection => new ServerAdministrationState(
                ServerCreation.ReadMode(connection),
                ServerCreation.ReadLimit(connection),
                ServerCreation.ListCreators(connection)
                    .ConvertAll(account => new ServerCreator(account.Id.Value, account.Username)),
                [.. SettingRules.All.Select(setting => Describe(setting, SettingStore.ReadRule(connection, setting)))]),
            cancellationToken);
    }

    /// <summary>Lists the Servers whose name begins with a word, also suspended and deleted ones.</summary>
    public async Task<FoundServers> SearchAsync(string word, CancellationToken cancellationToken)
    {
        if (!Username.CanBeginWith(word))
        {
            return new FoundServers([], HasMore: false);
        }

        return await _database.ReadAsync(
            connection =>
            {
                // One more than shown, which tells whether there are more.
                List<ServerRow> found = ServerStore.Search(connection, word, MostListed + 1);
                return new FoundServers(
                    [.. found.Take(MostListed).Select(server => Describe(connection, server))],
                    found.Count > MostListed);
            },
            cancellationToken);
    }

    public async Task<NodeLogPage> ReadLogAsync(long before, CancellationToken cancellationToken)
    {
        ActionLog log = await _database.ReadAsync(
            connection => ActionLogStore.Read(connection, server: null, before, LogPage),
            cancellationToken);
        return new NodeLogPage([.. log.Entries.Select(Describe)], log.HasMore);
    }

    public async Task<AdministrationError> SaveCreationAsync(
        AccountId nodeAdmin,
        ServerCreationRequest request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(request.Mode) || request.ServersPerAccount is < 1 or > ServerCreation.HighestLimit)
        {
            return AdministrationError.InvalidServerCreation;
        }

        string subject = $"creating Servers: {request.Mode}, {request.ServersPerAccount} per account";
        return await ChangeNodeAsync(
            new ActionEntry(LoggedAction.NodeSettingsChanged, nodeAdmin, Subject: subject),
            connection =>
            {
                ServerCreation.Save(connection, request.Mode, request.ServersPerAccount);
                return true;
            },
            cancellationToken);
    }

    /// <summary>Lets one account create Servers, or takes that back.</summary>
    public async Task<AdministrationError> SetCreatorAsync(
        AccountId nodeAdmin,
        ServerCreatorRequest request,
        CancellationToken cancellationToken)
    {
        AccountId? account = await _database.ReadAsync(
            connection => AccountStore.FindByUsername(connection, request.Username),
            cancellationToken);
        if (account is not AccountId known)
        {
            return AdministrationError.NotFound;
        }

        LoggedAction action = request.IsAllowed ? LoggedAction.ServerCreatorAdded : LoggedAction.ServerCreatorRemoved;
        return await ChangeNodeAsync(
            new ActionEntry(action, nodeAdmin, Account: known),
            connection => request.IsAllowed
                ? ServerCreation.AddCreator(connection, known)
                : ServerCreation.RemoveCreator(connection, known),
            cancellationToken);
    }

    /// <summary>Changes a default and its limits for all Servers.</summary>
    public async Task<AdministrationError> SaveSettingAsync(
        AccountId nodeAdmin,
        AdministeredSetting request,
        CancellationToken cancellationToken)
    {
        var setting = (ServerSetting)request.Setting;
        var rule = new SettingRule(request.Default, request.Lowest, request.Highest);
        if (!SettingRules.IsKnown(setting) || !SettingRules.IsAllowed(setting, rule))
        {
            return AdministrationError.InvalidServerLimit;
        }

        string subject = $"{setting}: {rule.Default} ({rule.Lowest} to {rule.Highest})";
        return await ChangeNodeAsync(
            new ActionEntry(LoggedAction.NodeSettingsChanged, nodeAdmin, Subject: subject),
            connection =>
            {
                SettingStore.SetRule(connection, setting, rule);
                return true;
            },
            cancellationToken);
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

    private static AdministeredSetting Describe(ServerSetting setting, SettingRule rule)
    {
        return new AdministeredSetting((int)setting, rule.Default, rule.Lowest, rule.Highest);
    }

    private static NodeLogEntry Describe(LogEntry entry)
    {
        return new NodeLogEntry(
            (long)entry.EntryId,
            (long)entry.HappenedAtMs,
            entry.Action.ToString(),
            entry.ActorName,
            entry.AccountName,
            entry.Subject,
            entry.Reason);
    }

    private static ServerSummary Describe(SqliteConnection connection, ServerRow server)
    {
        IEnumerable<ServerLimit> limits =
            from setting in SettingRules.All
            let limit = SettingStore.FindLimit(connection, server.Number, setting)
            where limit is not null
            select new ServerLimit((int)setting, limit.Value);
        return new ServerSummary(
            server.Id.ToString(),
            server.Name,
            server.DisplayName,
            server.IsListed,
            AccountStore.ReadUsername(connection, server.Owner),
            MemberStore.Count(connection, server.Number),
            server.SuspensionReason,
            server.DeletedAt,
            [.. limits]);
    }

    private async Task<AdministrationError> ChangeNodeAsync(
        ActionEntry entry,
        Func<SqliteConnection, bool> tryChange,
        CancellationToken cancellationToken)
    {
        AccountActionError error = await _database.WriteForNodeAdminAsync(entry, _time, tryChange, cancellationToken);
        return AdministrationProblem.From(error).Error;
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
