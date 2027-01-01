using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Mail;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Mail;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

public sealed class MailAdministrationTests : IAsyncLifetime
{
    private readonly TestAccounts _test = new();
    private readonly TestMailServer _server = new();
    private MailAdministration? _administration;
    private Session? _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private MailSettings Settings => new(
        "localhost",
        _server.Port,
        MailEncryption.None,
        TestMailServer.Username,
        "node@example.org",
        "https://chat.example.org");

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync(TestEnd);
        _administration = new MailAdministration(_test.Mail, _test.SecondFactor, _test.Clock);
        _nodeAdmin = await _test.StartSessionAsync(await _test.CreateNodeAdminAsync("Admin", TestEnd), TestEnd);
    }

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        await _test.DisposeAsync();
    }

    [Fact]
    public async Task Save_WithoutAPassword_KeepsTheStoredOne()
    {
        Assert.Equal(AdministrationError.None, await SaveAsync(Settings, TestMailServer.Password));

        MailSettings changed = Settings with { Sender = "other@example.org" };
        Assert.Equal(AdministrationError.None, await SaveAsync(changed, password: ""));

        Assert.Equal(changed, _test.Mail.Settings);
        Assert.Equal(MailResult.Sent, await TestAsync());
    }

    [Fact]
    public async Task Save_ForAnotherServerOrUsername_NeverReusesThePassword()
    {
        Assert.Equal(AdministrationError.MailPasswordNeeded, await SaveAsync(Settings, password: ""));
        await SaveAsync(Settings, TestMailServer.Password);

        MailSettings[] changes =
        [
            Settings with { Host = "127.0.0.1" },
            Settings with { Port = 26 },
            Settings with { Encryption = MailEncryption.Tls },
            Settings with { Username = "other" },
        ];
        foreach (MailSettings change in changes)
        {
            Assert.Equal(AdministrationError.MailPasswordNeeded, await SaveAsync(change, password: ""));
        }

        Assert.Equal(Settings, _test.Mail.Settings);
    }

    [Fact]
    public async Task Save_WithWrongSettingsOrAWrongCode_ChangesNothing()
    {
        Assert.Equal(AdministrationError.InvalidMailSettings, await SaveAsync(Settings with { Port = 0 }, "x"));

        var request = new SaveMailRequest(Settings, TestMailServer.Password, "000000");
        AdministrationProblem problem = await _administration!.SaveAsync(_nodeAdmin!, request, TestEnd);

        Assert.Equal(AdministrationError.WrongCode, problem.Error);
        Assert.Null(_test.Mail.Settings);
    }

    [Fact]
    public async Task Test_WithAWrongRecipient_IsRefused()
    {
        (AdministrationProblem problem, _) =
            await _administration!.TestAsync(new TestMailRequest("anna"), TestEnd);

        Assert.Equal(AdministrationError.InvalidEmail, problem.Error);
    }

    private async Task<AdministrationError> SaveAsync(MailSettings settings, string password)
    {
        var request = new SaveMailRequest(settings, password, _test.ShowNextCode());
        return (await _administration!.SaveAsync(_nodeAdmin!, request, TestEnd)).Error;
    }

    private async Task<MailResult> TestAsync()
    {
        return (await _administration!.TestAsync(new TestMailRequest("anna@example.org"), TestEnd)).Tested!.Result;
    }
}
