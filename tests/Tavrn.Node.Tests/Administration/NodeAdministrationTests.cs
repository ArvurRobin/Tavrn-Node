using System.Text;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Legal;
using Tavrn.Node.SignUp;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Web;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

public sealed class NodeAdministrationTests : IAsyncLifetime
{
    private static readonly SignUpSettings s_openSignUp =
        new(SignUpMode.Open, NeedsApproval: true, MinimumAge: 18);

    private static readonly LegalInformation s_legal =
        new("Example Group", "Street 1", "mail@example.org", MorePrivacy: "", "Be kind.");

    private readonly TestAccounts _test = new();
    private LegalPage? _legalPage;
    private NodeAdministration? _node;
    private AccountId _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _nodeAdmin = await _test.CreateNodeAdminAsync("Admin", TestEnd);
        _legalPage = new LegalPage(_test.Database);
        _node = new NodeAdministration(
            _test.Administration,
            new SignUpPolicy(_test.Database),
            _legalPage,
            _test.Mail,
            new ConnectionRule(_test.Database),
            _test.InactiveAccounts,
            _test.Files,
            _test.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task OpenSignUp_NeedsTheCompleteLegalInformation()
    {
        Assert.Equal(
            AdministrationError.LegalInformationIncomplete,
            await _node!.SaveSignUpAsync(_nodeAdmin, s_openSignUp, TestEnd));

        Assert.Equal(AdministrationError.None, await _node.SaveLegalAsync(_nodeAdmin, s_legal, TestEnd));
        Assert.Equal(AdministrationError.None, await _node.SaveSignUpAsync(_nodeAdmin, s_openSignUp, TestEnd));
        Assert.Equal(
            AdministrationError.LegalInformationIncomplete,
            await _node.SaveLegalAsync(_nodeAdmin, s_legal with { Rules = " " }, TestEnd));

        AdministrationState state = await _node.ReadAsync(TestEnd);
        Assert.Equal(s_openSignUp, state.SignUp);
        Assert.Equal(s_legal, state.Legal);
    }

    [Fact]
    public async Task Save_WithValuesThatAreNotAllowed_ChangesNothing()
    {
        AdministrationState before = await _node!.ReadAsync(TestEnd);

        Assert.Equal(
            AdministrationError.InvalidSignUpSettings,
            await _node.SaveSignUpAsync(_nodeAdmin, SignUpSettings.Default with { MinimumAge = 0 }, TestEnd));
        Assert.Equal(
            AdministrationError.InvalidLegalInformation,
            await _node.SaveLegalAsync(_nodeAdmin, s_legal with { Email = "nonsense" }, TestEnd));
        Assert.Equal(
            AdministrationError.InvalidConnectionLimit,
            await _node.SaveConnectionLimitAsync(_nodeAdmin, 1, TestEnd));
        Assert.Equal(AdministrationError.InvalidInactivity, await _node.SaveInactivityAsync(_nodeAdmin, 5, TestEnd));
        Assert.Equal(AdministrationError.InvalidInactivity, await _node.SaveInactivityAsync(_nodeAdmin, 121, TestEnd));

        AdministrationState after = await _node.ReadAsync(TestEnd);
        Assert.Equal(before.SignUp, after.SignUp);
        Assert.Equal(before.Legal, after.Legal);
        Assert.Equal(before.ConnectionsPerAddress, after.ConnectionsPerAddress);
        Assert.Equal(24, after.InactiveMonths);
    }

    [Fact]
    public async Task SaveInactivity_AlsoChangesThePrivacyNotice()
    {
        Assert.Equal(AdministrationError.None, await _node!.SaveInactivityAsync(_nodeAdmin, 18, TestEnd));

        Assert.Equal(18, (await _node.ReadAsync(TestEnd)).InactiveMonths);
        Assert.Contains("18 months", Encoding.UTF8.GetString(_legalPage!.Html.Span), StringComparison.Ordinal);
    }
}
