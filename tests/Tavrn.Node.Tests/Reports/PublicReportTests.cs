using System.Net;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Mail;
using Tavrn.Node.Reports;
using Tavrn.Node.SignUp;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Reports;

/// <summary>Reports of people without an account, and what Node Admins decide about them.</summary>
public sealed class PublicReportTests : IAsyncLifetime
{
    private static readonly PublicReportRequest s_report =
        new("Server Tavern, channel general", "It shows my flat.", "Carla", "", IsHonest: true);

    private readonly TestAccounts _test = new();
    private PublicReports _reports = null!;
    private ReportAdministration _administration = null!;
    private SignUpPolicy _signUp = null!;
    private AccountId _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        _signUp = new SignUpPolicy(_test.Database);
        await SetSignUpAsync(SignUpMode.Open);
        _reports = new PublicReports(_test.Database, _signUp, _test.Mail, _test.Clock);
        _administration = new ReportAdministration(_test.Database, _test.Mail, _test.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Report_ReachesTheNodeAdminAndIsForgottenAfterTheDecision()
    {
        Assert.Equal((PublicReportError.None, false), await SendAsync(s_report));

        NodeReport report = Assert.Single((await _administration.ListAsync(TestEnd)).Reports);
        Assert.Equal(
            (null, "Server Tavern, channel general", "It shows my flat.", "Carla"),
            (report.Server, report.Place, report.Reason, report.Reporter));
        Assert.Null((await DecideAsync(report.Id)).UnreachedEmail);

        Assert.Empty((await _administration.ListAsync(TestEnd)).Reports);
        Assert.Equal(0L, await _test.ReadAsync("SELECT COUNT(*) FROM reports", TestEnd));
    }

    [Fact]
    public async Task NodeWithoutOpenSignUp_TakesNoPublicReports()
    {
        await SetSignUpAsync(SignUpMode.InviteOnly);

        Assert.False(_reports.IsOpen);
        Assert.Equal((PublicReportError.NotPublic, null), await SendAsync(s_report));
    }

    [Fact]
    public async Task IncompleteReport_IsRefused()
    {
        Assert.Equal((PublicReportError.InvalidReport, null), await SendAsync(s_report with { Place = " " }));
        Assert.Equal((PublicReportError.InvalidReport, null), await SendAsync(s_report with { Reason = "" }));
        Assert.Equal((PublicReportError.InvalidReport, null), await SendAsync(s_report with { IsHonest = false }));
        Assert.Equal((PublicReportError.InvalidEmail, null), await SendAsync(s_report with { Email = "carla" }));
        string tooLong = new('x', PublicReports.LongestReason + 1);
        Assert.Equal((PublicReportError.InvalidReport, null), await SendAsync(s_report with { Reason = tooLong }));
        Assert.Equal((PublicReportError.None, false), await SendAsync(s_report with { Name = "" }));
    }

    [Fact]
    public async Task Address_CanSendFivePerHour()
    {
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal((PublicReportError.None, false), await SendAsync(s_report));
        }

        Assert.Equal((PublicReportError.TooManyReports, null), await SendAsync(s_report));
        Assert.Equal((PublicReportError.None, false), await SendAsync(s_report, "192.0.2.7"));
        _test.Clock.Now += TimeSpan.FromHours(1);
        Assert.Equal((PublicReportError.None, false), await SendAsync(s_report));
    }

    [Fact]
    public async Task FullList_TakesNoMore()
    {
        await _test.RunAsync(
            """
            WITH RECURSIVE numbers (n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < 1000)
            INSERT INTO reports (reason, reported_at, visible_to_node_at, place, contact_name, contact_email)
            SELECT 'x', 1, 1, 'x', '', '' FROM numbers
            """,
            TestEnd);

        Assert.Equal((PublicReportError.TooManyReports, null), await SendAsync(s_report));
        Assert.True((await _administration.ListAsync(TestEnd)).HasMore);
    }

    [Fact]
    public async Task ReportWithAnEmail_IsConfirmedAndAnsweredByEmail()
    {
        await using var mailServer = new TestMailServer();
        await SetUpMailAsync(mailServer);

        Assert.Equal((PublicReportError.None, true), await SendAsync(s_report with { Email = "carla@example.org" }));
        string confirmation = Assert.Single(mailServer.Messages);

        // The address could belong to someone else, so that person must not get to read the report.
        Assert.DoesNotContain("flat", confirmation, StringComparison.Ordinal);

        NodeReport report = Assert.Single((await _administration.ListAsync(TestEnd)).Reports);
        Assert.Null((await DecideAsync(report.Id)).UnreachedEmail);
        Assert.Equal(2, mailServer.Messages.Count);
        Assert.Contains("It was deleted.", mailServer.Messages[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task DecisionThatCannotBeSent_ReturnsTheAddressOnce()
    {
        await SendAsync(s_report with { Email = "carla@example.org" });
        NodeReport report = Assert.Single((await _administration.ListAsync(TestEnd)).Reports);

        Assert.Equal("carla@example.org", (await DecideAsync(report.Id)).UnreachedEmail);
    }

    private async Task SetSignUpAsync(SignUpMode mode)
    {
        await _signUp.SaveAsync(
            new SignUpSettings(mode, NeedsApproval: false, MinimumAge: 16),
            TestEnd);
    }

    private async Task SetUpMailAsync(TestMailServer server)
    {
        await _test.SetUpMailAsync(
            server.Port,
            TestMailServer.Username,
            TestMailServer.Password,
            MailEncryption.None,
            TestEnd);
    }

    private async Task<(PublicReportError Error, bool? IsConfirmed)> SendAsync(
        PublicReportRequest request,
        string address = "192.0.2.1")
    {
        (PublicReportError error, PublicReportResult? result) =
            await _reports.AddAsync(request, IPAddress.Parse(address), TestEnd);
        return (error, result?.IsConfirmedByEmail);
    }

    private async Task<DecidedReport> DecideAsync(long id)
    {
        var request = new DecideNodeReportRequest(id, IsUpheld: true, "It was deleted.", DeletesMessage: false);
        (AdministrationProblem problem, DecidedReport? decided) =
            await _administration.DecideAsync(_nodeAdmin, request, TestEnd);
        Assert.Equal(AdministrationError.None, problem.Error);
        return decided!;
    }
}
