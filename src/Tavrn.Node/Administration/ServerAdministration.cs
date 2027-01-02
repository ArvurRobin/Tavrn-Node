using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Files;
using Tavrn.Node.Servers;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Administration;

/// <summary>
/// What Node Admins decide for all Servers: who may create them, and their limits. It also finds Servers and shows the
/// log of the Node.
/// </summary>
internal sealed class ServerAdministration
{
    private const int MostListed = 50;
    private const int LogPage = 50;

    private readonly Database _database;
    private readonly TimeProvider _time;

    public ServerAdministration(Database database, TimeProvider time)
    {
        _database = database;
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
            FileStore.ReadStoredBytes(connection, server.Number),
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
}
