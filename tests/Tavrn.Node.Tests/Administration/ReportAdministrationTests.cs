using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Reports;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Chat;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

/// <summary>Which reports of a Server reach the Node Admins, and what they can do about them.</summary>
public sealed class ReportAdministrationTests : IAsyncLifetime
{
    private readonly TestChat _test = new();
    private ReportAdministration _reports = null!;
    private AccountId _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Servers.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _nodeAdmin = await Accounts.SignUpAsync("Admin", TestEnd);
        await Accounts.RunAsync("UPDATE accounts SET is_node_admin = 1 WHERE username = 'Admin'", TestEnd);
        _reports = new ReportAdministration(Accounts.Database, Accounts.Mail, Accounts.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task ReportAboutAMember_ReachesTheNodeAdminAfterSevenDays()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Buy cheap things");
        await ReportAsync(_test.Ben, message);

        Accounts.Clock.Now += ReportActions.TimeForModerators - TimeSpan.FromMinutes(1);
        Assert.Empty(await ListAsync());
        Assert.Equal(AdministrationError.NotFound, await DecideAsync(1, deletesMessage: true));

        Accounts.Clock.Now += TimeSpan.FromMinutes(1);
        NodeReport report = Assert.Single(await ListAsync());
        Assert.Equal(
            ("Tavern", "general", "Ben", "Anna", "Buy cheap things"),
            (report.Server, report.Place, report.Reporter, report.Author, report.Text));
    }

    [Fact]
    public async Task ReportAboutAnAdminOrTheServer_ReachesTheNodeAdminAtOnce()
    {
        ulong message = await _test.SendAsync(_test.Owner, "I can do what I want");
        await ReportAsync(_test.Ben, message);
        await ReportAsync(_test.Ben, message: 0);

        IReadOnlyList<NodeReport> reports = await ListAsync();

        Assert.Equal([true, false], reports.Select(report => report.IsAboutMessage));
        Assert.Equal(["I can do what I want", null], reports.Select(report => report.Text));
    }

    [Fact]
    public async Task Decision_DeletesTheMessageAndTellsEveryoneInvolved()
    {
        ulong message = await _test.SendAsync(_test.Owner, "Forbidden");
        await ReportAsync(_test.Ben, message);
        long report = Assert.Single(await ListAsync()).Id;

        Assert.Equal(AdministrationError.None, await DecideAsync(report, deletesMessage: true));

        Assert.True((await _test.ReadAsync(_test.Anna, message)).IsDeleted);
        Assert.Equal(NoticeKind.ReportUpheld, Assert.Single(await _test.ListNoticesAsync(_test.Ben)).Kind);
        Notice owners = Assert.Single(await _test.ListNoticesAsync(_test.Owner));
        Assert.Equal((NoticeKind.MessageDeleted, "Against the law"), (owners.Kind, owners.Text));

        IList<LogEntry> log = await _test.Servers.ReadLogAsync();
        Assert.Equal(
            [LoggedAction.MessageDeleted, LoggedAction.ReportDecided],
            log.Take(2).Select(entry => entry.Action));
        Assert.Empty(await ListAsync());
        Assert.Equal(AdministrationError.NotFound, await DecideAsync(report, deletesMessage: true));
    }

    [Fact]
    public async Task Decision_IsOnlyForNodeAdminsAndNeedsAnAnswer()
    {
        await ReportAsync(_test.Ben, message: 0);
        long report = Assert.Single(await ListAsync()).Id;

        var request = new DecideNodeReportRequest(report, IsUpheld: false, "No", DeletesMessage: false);
        (AdministrationProblem byOwner, _) = await _reports.DecideAsync(_test.Owner, request, TestEnd);
        (AdministrationProblem withoutAnswer, _) =
            await _reports.DecideAsync(_nodeAdmin, request with { Answer = " " }, TestEnd);

        Assert.Equal(
            (AdministrationError.NotAllowed, AdministrationError.InvalidReason),
            (byOwner.Error, withoutAnswer.Error));
        Assert.Single(await ListAsync());
    }

    [Fact]
    public async Task DeletedAccount_TakesItsOpenReportsAlong()
    {
        await ReportAsync(_test.Ben, message: 0);
        await Accounts.Database.WriteAsync(
            connection => AccountArchive.Add(connection, _test.Ben, deletesMessages: false, Accounts.Clock.Now),
            TestEnd);
        Accounts.Clock.Now += AccountArchive.Lifetime;

        await Accounts.Database.WriteAsync(
            connection => AccountArchive.Empty(connection, Accounts.Clock.Now),
            TestEnd);

        Assert.Empty(await ListAsync());
    }

    private async Task ReportAsync(AccountId reporter, ulong message)
    {
        var report = new ReportRequest { MessageId = message, Reason = "Please look" };
        await _test.Servers.SucceedAsync(reporter, new Request { Report = report });
    }

    private async Task<IReadOnlyList<NodeReport>> ListAsync()
    {
        return (await _reports.ListAsync(TestEnd)).Reports;
    }

    private async Task<AdministrationError> DecideAsync(long report, bool deletesMessage)
    {
        var request = new DecideNodeReportRequest(report, IsUpheld: true, "Against the law", deletesMessage);
        return (await _reports.DecideAsync(_nodeAdmin, request, TestEnd)).Problem.Error;
    }
}
