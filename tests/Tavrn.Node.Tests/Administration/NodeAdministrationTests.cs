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
    private NodeAdministration? _node;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _node = new NodeAdministration(
            _test.Administration,
            new SignUpPolicy(_test.Database),
            new LegalPage(_test.Database),
            _test.Mail,
            new ConnectionRule(_test.Database));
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
            await _node!.SaveSignUpAsync(s_openSignUp, TestEnd));

        Assert.Equal(AdministrationError.None, await _node.SaveLegalAsync(s_legal, TestEnd));
        Assert.Equal(AdministrationError.None, await _node.SaveSignUpAsync(s_openSignUp, TestEnd));
        Assert.Equal(
            AdministrationError.LegalInformationIncomplete,
            await _node.SaveLegalAsync(s_legal with { Rules = " " }, TestEnd));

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
            await _node.SaveSignUpAsync(SignUpSettings.Default with { MinimumAge = 0 }, TestEnd));
        Assert.Equal(
            AdministrationError.InvalidLegalInformation,
            await _node.SaveLegalAsync(s_legal with { Email = "nonsense" }, TestEnd));
        Assert.Equal(
            AdministrationError.InvalidConnectionLimit,
            await _node.SaveConnectionLimitAsync(1, TestEnd));

        AdministrationState after = await _node.ReadAsync(TestEnd);
        Assert.Equal(before.SignUp, after.SignUp);
        Assert.Equal(before.Legal, after.Legal);
        Assert.Equal(before.ConnectionsPerAddress, after.ConnectionsPerAddress);
    }
}
