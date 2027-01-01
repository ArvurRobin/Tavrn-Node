using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Servers.Access;

/// <summary>
/// Knows what each member may do. It keeps what it has worked out, because apps ask again and again, while roles and
/// channels rarely change.
/// </summary>
/// <remarks>
/// A kept result must never outlive a change. So whoever changes something that counts here calls
/// <see cref="MarkChanged"/> within the same database change:
/// <list type="bullet">
/// <item>Until the change is saved, nothing is kept for that Server, and each check reads from its own connection. The
/// change itself already sees the new state then, and everyone else still the old one.</item>
/// <item>Afterwards, a result is only kept if it was read from the newest version. A slow query may still have seen the
/// state before the change.</item>
/// </list>
/// </remarks>
internal sealed class Permissions : IDisposable
{
    /// <summary>When more members are kept than this, it starts from the beginning. They need about 2 MB.</summary>
    private const int MostKept = 20_000;

    private readonly Database _database;
    private readonly Lock _lock = new();
    private readonly Dictionary<ServerNumber, KeptServer> _servers = [];

    // Servers with changes that are not saved yet.
    private readonly HashSet<ServerNumber> _changing = [];
    private int _keptMembers;

    public Permissions(Database database)
    {
        _database = database;
        _database.Saved += ForgetChanged;
    }

    public void Dispose()
    {
        _database.Saved -= ForgetChanged;
    }

    /// <summary>Returns what an account may do on a Server, or nothing if it is no member.</summary>
    /// <param name="connection">The connection of the change or of the query that needs to know it.</param>
    /// <param name="server">Which Server.</param>
    /// <param name="account">Which account.</param>
    public MemberAccess? Find(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        lock (_lock)
        {
            if (!_changing.Contains(server)
                && _servers.TryGetValue(server, out KeptServer? kept)
                && kept.Members.TryGetValue(account, out MemberAccess? access))
            {
                return access;
            }
        }

        return Load(connection, server, account);
    }

    /// <summary>Returns the roles, groups and channels that the checks for a Server are based on.</summary>
    public ServerLayout GetLayout(SqliteConnection connection, ServerNumber server)
    {
        long version = LayoutStore.ReadVersion(connection, server);
        return GetLayout(connection, server, version);
    }

    /// <summary>Returns everyone who is a member of a Server.</summary>
    public IReadOnlyList<AccountId> ListMembers(SqliteConnection connection, ServerNumber server)
    {
        long version = LayoutStore.ReadVersion(connection, server);
        lock (_lock)
        {
            if (FindCurrent(server, version)?.AllIds is AccountId[] known)
            {
                return known;
            }
        }

        AccountId[] members = [.. MemberStore.ListIds(connection, server)];
        lock (_lock)
        {
            if (FindCurrent(server, version) is KeptServer kept)
            {
                kept.AllIds = members;
            }
        }

        return members;
    }

    /// <summary>
    /// Forgets what is known about a Server. Must be called at the end of every change that concerns its members, their
    /// roles and groups, its channels or its Owner.
    /// </summary>
    public void MarkChanged(SqliteConnection connection, ServerNumber server)
    {
        long version = LayoutStore.RaiseVersion(connection, server);
        lock (_lock)
        {
            _changing.Add(server);
            Forget(server);
            _servers[server] = new KeptServer(version);
        }
    }

    private MemberAccess? Load(SqliteConnection connection, ServerNumber server, AccountId account)
    {
        MemberRow? member = LayoutStore.FindMember(connection, server, account);
        if (member is null)
        {
            // Not kept, because anyone can ask for any Server and would fill the memory.
            return null;
        }

        long version = LayoutStore.ReadVersion(connection, server);
        ServerLayout layout = GetLayout(connection, server, version);
        RoleLayout role = layout.FindRole(member.Role)!;
        List<long> groups = LayoutStore.ReadGroupsOf(connection, server, account);
        AccessProfile profile = GetProfile(server, version, layout, role, groups, account);
        var access = new MemberAccess(account, role, member.IsOwner, member.TimedOutUntil, profile, layout);
        lock (_lock)
        {
            if (FindCurrent(server, version) is KeptServer kept && kept.Members.TryAdd(account, access))
            {
                _keptMembers++;
                if (_keptMembers > MostKept)
                {
                    ForgetAll();
                }
            }
        }

        return access;
    }

    private ServerLayout GetLayout(SqliteConnection connection, ServerNumber server, long version)
    {
        lock (_lock)
        {
            if (FindCurrent(server, version)?.Layout is ServerLayout known)
            {
                return known;
            }
        }

        ServerLayout layout = LayoutStore.Read(connection, server);
        lock (_lock)
        {
            if (FindCurrent(server, version) is KeptServer kept)
            {
                kept.Layout = layout;
            }
        }

        return layout;
    }

    private AccessProfile GetProfile(
        ServerNumber server,
        long version,
        ServerLayout layout,
        RoleLayout role,
        List<long> groups,
        AccountId account)
    {
        if (!role.IsAdmin && layout.HasOwnRules(account))
        {
            return layout.CreateProfile(role, groups, account);
        }

        // Everyone with the same role and the same groups may do the same.
        string key = role.IsAdmin ? "" : string.Join(' ', groups.Prepend(role.Id));
        lock (_lock)
        {
            if (FindCurrent(server, version)?.Profiles.GetValueOrDefault(key) is AccessProfile known)
            {
                return known;
            }
        }

        AccessProfile profile = layout.CreateProfile(role, groups, account);
        lock (_lock)
        {
            FindCurrent(server, version)?.Profiles.TryAdd(key, profile);
        }

        return profile;
    }

    /// <summary>
    /// Returns where to keep something that was read from this version, or nothing if it is not the newest one. Must
    /// run inside the lock.
    /// </summary>
    private KeptServer? FindCurrent(ServerNumber server, long version)
    {
        if (_changing.Contains(server))
        {
            return null;
        }

        if (!_servers.TryGetValue(server, out KeptServer? kept))
        {
            kept = new KeptServer(version);
            _servers.Add(server, kept);
        }

        return kept.Version == version ? kept : null;
    }

    /// <summary>Runs when changes were saved.</summary>
    private void ForgetChanged()
    {
        lock (_lock)
        {
            _changing.Clear();
        }
    }

    private void Forget(ServerNumber server)
    {
        if (_servers.Remove(server, out KeptServer? kept))
        {
            _keptMembers -= kept.Members.Count;
        }
    }

    private void ForgetAll()
    {
        // The versions stay, because a slow query may still bring an old state.
        foreach ((ServerNumber server, KeptServer kept) in _servers)
        {
            _servers[server] = new KeptServer(kept.Version);
        }

        _keptMembers = 0;
    }

    private sealed class KeptServer(long version)
    {
        public long Version { get; } = version;

        public ServerLayout? Layout { get; set; }

        public AccountId[]? AllIds { get; set; }

        public Dictionary<AccountId, MemberAccess> Members { get; } = [];

        public Dictionary<string, AccessProfile> Profiles { get; } = [];
    }
}
