using System.Reflection;
using System.Text.RegularExpressions;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Servers;
using Tavrn.Node.Tests.Accounts;
using Xunit;

namespace Tavrn.Node.Tests.Servers;

/// <summary>
/// Looks at every query about Servers. Many Servers share the same tables, so a query that forgets to name its Server
/// would show or change the data of others. And without an index, a large Server would slow down all of them.
/// </summary>
public sealed partial class ServerSqlTests : IAsyncLifetime
{
    /// <summary>These are meant to look at all Servers, each for a reason.</summary>
    private static readonly string[] s_acrossServers =
    [
        // The Servers of one account.
        "MemberStore.CountJoinedSql",
        "MemberStore.ListServersSql",
        "MemberStore.ForgetAccountSql",

        // An invitation is found by its secret code, and says itself to which Server it belongs.
        "JoinStore.FindInviteSql",

        // The daily clean-up.
        "JoinStore.RemoveOldInvitesSql",
        "JoinStore.RemoveOldApplicationsSql",
        "MemberStore.RemoveOldTimeOutsSql",

        // The values that count for all Servers.
        "SettingStore.ReadRuleSql",
        "SettingStore.SetRuleSql",
    ];

    private readonly TestAccounts _test = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> EveryQuery()
    {
        var data = new TheoryData<string, string>();
        IEnumerable<Type> types = typeof(NodeHost).Assembly.GetTypes()
            .Where(type => type.Namespace is string name
                && (name.StartsWith(typeof(ServerStore).Namespace!, StringComparison.Ordinal)
                    || name == typeof(ActionLogStore).Namespace));
        foreach (Type type in types)
        {
            const BindingFlags Constants =
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (FieldInfo field in type.GetFields(Constants))
            {
                if (field.IsLiteral && field.Name.EndsWith("Sql", StringComparison.Ordinal))
                {
                    data.Add($"{type.Name}.{field.Name}", (string)field.GetRawConstantValue()!);
                }
            }
        }

        return data;
    }

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public void Queries_AreFound()
    {
        Assert.True(EveryQuery().Count > 80);
    }

    [Theory]
    [MemberData(nameof(EveryQuery))]
    public void Query_NamesItsServer(string name, string sql)
    {
        // The table of the Servers itself has other ways to find one, and is checked by the tests of each request.
        if (!TablesOfServers().IsMatch(sql) || name.StartsWith("ServerStore.", StringComparison.Ordinal))
        {
            return;
        }

        Assert.NotEqual(s_acrossServers.Contains(name), sql.Contains("$server", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(EveryQuery))]
    public async Task Query_UsesAnIndex(string name, string sql)
    {
        // The clean-up visits every Server once a day, and only Node Admins see the short list of those who may create
        // Servers.
        if (name is "ServerStore.ListNumbersSql" or "ServerCreation.ListCreatorsSql")
        {
            return;
        }

        string plan = await _test.ExplainAsync(sql, TestEnd);

        // Adding single rows and reading counters needs no table to be searched.
        Assert.DoesNotMatch(TableScan(), plan);
    }

    [GeneratedRegex(
        @"\b(roles|groups|role_levels|group_levels|server_members|group_members|categories|channels|channel_levels"
            + @"|server_invites|server_applications|server_bans|server_time_outs|server_limits|server_settings)\b")]
    private static partial Regex TablesOfServers();

    [GeneratedRegex(@"SCAN (?!CONSTANT ROW)")]
    private static partial Regex TableScan();
}
