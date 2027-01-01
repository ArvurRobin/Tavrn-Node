using Tavrn.Node.Accounts;
using Tavrn.Node.Tests.Chat;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Reports;

/// <summary>What members report, and what the moderators of the Server decide about it.</summary>
public sealed class ReportTests : IAsyncLifetime
{
    private readonly TestChat _test = new();
    private AccountId _moderator;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _moderator = await _test.AddModeratorAsync("Mia");
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Report_IsDecidedByAModeratorAndAnswered()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Buy cheap things");
        await ReportAsync(_test.Ben, message, "Spam");

        Report report = Assert.Single(await ListAsync(_moderator));
        Assert.Equal(
            ("Spam", (ulong)_test.Ben.Value, "Buy cheap things"),
            (report.Reason, report.ReporterId, report.Message.Text));
        await DecideAsync(_moderator, report, isUpheld: true, "It is advertising.");

        Assert.Empty(await ListAsync(_moderator));
        Notice notice = Assert.Single(await _test.ListNoticesAsync(_test.Ben));
        Assert.Equal(
            (NoticeKind.ReportUpheld, "general", "It is advertising."),
            (notice.Kind, notice.Place, notice.Text));
        Assert.Empty(await _test.ListNoticesAsync(_test.Anna));
        LogEntry entry = (await _test.Servers.ReadLogAsync())[0];
        Assert.Equal((LoggedAction.ReportDecided, "It is advertising."), (entry.Action, entry.Reason));

        // The log must not tell everyone who reads it who has reported someone.
        Assert.Equal(0ul, entry.AccountId);
        Assert.Equal(0L, await _test.CountAsync("reports"));
    }

    [Fact]
    public async Task Reports_AreOnlyShownToThoseWhoCanDeleteTheMessage()
    {
        ulong hidden = await _test.CreateHiddenChannelAsync("secret");
        ulong message = await _test.SendAsync(_test.Owner, "Hidden", channel: hidden);
        ulong role = await _test.Servers.FindRoleAsync(RoleKind.Admin);
        AccountId admin = await _test.Servers.AddMemberAsync("Ada");
        await _test.Servers.SetRoleAsync(_test.Owner, admin, role);
        await ReportAsync(admin, message, "Not nice");

        var list = new Request { ListReports = new ListReportsRequest() };
        Assert.Equal(ErrorCode.NotAllowed, await _test.Servers.FailAsync(_test.Anna, list));
        Assert.Single(await ListAsync(admin));
        await _test.Servers.SetRuleAsync(hidden, await CreateBanOfModeratorsAsync());
        Assert.Empty(await ListAsync(_moderator));
        var decide = new DecideReportRequest { ReportId = 1, Answer = "Fine" };
        Assert.Equal(
            ErrorCode.NotFound,
            await _test.Servers.FailAsync(_moderator, new Request { DecideReport = decide }));
    }

    [Fact]
    public async Task Moderator_CannotDecideAboutTheOwnMessage()
    {
        ulong message = await _test.SendAsync(_moderator, "I am the law");
        await ReportAsync(_test.Ben, message, "Rude");

        Assert.Empty(await ListAsync(_moderator));
        var decide = new DecideReportRequest { ReportId = 1, Answer = "Fine" };
        Assert.Equal(
            ErrorCode.NotAllowed,
            await _test.Servers.FailAsync(_moderator, new Request { DecideReport = decide }));
        Assert.Single(await ListAsync(_test.Owner));
    }

    [Fact]
    public async Task SecondReportOfTheSameMessage_ChangesNothing()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Buy cheap things");
        await ReportAsync(_test.Ben, message, "Spam");
        await ReportAsync(_test.Ben, message, "Spam again");
        await ReportAsync(_test.Owner, message, "Spam too");

        Assert.Equal(["Spam", "Spam too"], (await ListAsync(_moderator)).Select(report => report.Reason));
    }

    [Fact]
    public async Task Reporter_HasALimit()
    {
        for (int i = 0; i < 20; i++)
        {
            await ReportAsync(_test.Ben, await _test.SendAsync(_test.Anna, "Spam"), "Spam");
        }

        var report = new ReportRequest { MessageId = await _test.SendAsync(_test.Anna, "Spam"), Reason = "Spam" };
        Assert.Equal(ErrorCode.TooMany, await _test.Servers.FailAsync(_test.Ben, new Request { Report = report }));
        Assert.Equal(20, (await ListAsync(_moderator)).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Report_NeedsAReason(string reason)
    {
        ulong message = await _test.SendAsync(_test.Anna, "Hello");

        var report = new ReportRequest { MessageId = message, Reason = reason };
        Assert.Equal(
            ErrorCode.InvalidReason,
            await _test.Servers.FailAsync(_test.Ben, new Request { Report = report }));
    }

    [Fact]
    public async Task ReportOfADeletedChannel_CanStillBeAnswered()
    {
        ulong news = await _test.Servers.CreateChannelAsync("news");
        ulong message = await _test.SendAsync(_test.Anna, "Spam", channel: news);
        await ReportAsync(_test.Ben, message, "Spam");
        var delete = new DeleteChannelRequest { ChannelId = news };
        await _test.Servers.SucceedAsync(_test.Owner, new Request { DeleteChannel = delete });
        await _test.Servers.Accounts.RemoveMessagesAsync(TestContext.Current.CancellationToken);

        Report report = Assert.Single(await ListAsync(_moderator));
        Assert.True(report.Message.IsDeleted);
        await DecideAsync(_moderator, report, isUpheld: false, "It is gone.");

        Assert.Equal(NoticeKind.ReportRejected, Assert.Single(await _test.ListNoticesAsync(_test.Ben)).Kind);
    }

    [Fact]
    public async Task Notices_DisappearAfterHalfAYearOrOnRequest()
    {
        ulong message = await _test.SendAsync(_test.Anna, "Spam");
        await _test.DeleteAsync(_moderator, message, "Spam");
        await _test.DeleteAsync(_moderator, await _test.SendAsync(_test.Anna, "Spam"), "Again");
        IList<Notice> notices = await _test.ListNoticesAsync(_test.Anna);
        Assert.Equal(["Again", "Spam"], notices.Select(notice => notice.Text));

        TestAccounts().Clock.Now += TimeSpan.FromDays(182);
        await CleanUpAsync(leftOver: 2);
        TestAccounts().Clock.Now += TimeSpan.FromDays(2);
        await CleanUpAsync(leftOver: 0);
    }

    private Accounts.TestAccounts TestAccounts()
    {
        return _test.Servers.Accounts;
    }

    private async Task CleanUpAsync(int leftOver)
    {
        await TestAccounts().CleanUpUntilAsync(
            $"SELECT COUNT(*) = {leftOver} FROM notices",
            TestContext.Current.CancellationToken);
    }

    /// <summary>Takes the channel away from the role of the moderator.</summary>
    private async Task<ChannelRule> CreateBanOfModeratorsAsync()
    {
        LoadedServer server = await _test.Servers.LoadAsync(_test.Owner);
        return new ChannelRule
        {
            RoleId = server.Roles.Roles.Single(role => role.Name == "Role of Mia").RoleId,
            Levels = { Tests.Servers.TestServers.Level(Permission.Messages, level: 0) },
        };
    }

    private async Task ReportAsync(AccountId reporter, ulong message, string reason)
    {
        var report = new ReportRequest { MessageId = message, Reason = reason };
        await _test.Servers.SucceedAsync(reporter, new Request { Report = report });
    }

    private async Task<IList<Report>> ListAsync(AccountId moderator)
    {
        var list = new Request { ListReports = new ListReportsRequest() };
        return (await _test.Servers.SucceedAsync(moderator, list)).ReportList.Reports;
    }

    private async Task DecideAsync(AccountId moderator, Report report, bool isUpheld, string answer)
    {
        var decide = new DecideReportRequest { ReportId = report.ReportId, IsUpheld = isUpheld, Answer = answer };
        await _test.Servers.SucceedAsync(moderator, new Request { DecideReport = decide });
    }
}
