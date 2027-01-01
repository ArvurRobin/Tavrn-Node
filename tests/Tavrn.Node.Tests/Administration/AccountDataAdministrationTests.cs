using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Chat;
using Tavrn.Protocol.Messages;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

/// <summary>What Node Admins do for people who cannot log in any more.</summary>
public sealed class AccountDataAdministrationTests : IAsyncLifetime
{
    private readonly TestChat _test = new();
    private AccountDataAdministration _data = null!;
    private AccountId _nodeAdmin;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Servers.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _nodeAdmin = await Accounts.SignUpAsync("Admin", TestEnd);
        await Accounts.RunAsync("UPDATE accounts SET is_node_admin = 1 WHERE username = 'Admin'", TestEnd);
        _data = new AccountDataAdministration(Accounts.SecondFactor, Accounts.Clock);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Fact]
    public async Task Export_IsOnlyAllowedForSuspendedAccountsAndIsLogged()
    {
        Assert.Equal(AdministrationError.NotFound, await AllowExportAsync(_nodeAdmin));
        await Accounts.Care.SuspendAsync(_nodeAdmin, _test.Anna, "Spam", TestEnd);

        Assert.Equal(AdministrationError.NotAllowed, await AllowExportAsync(_test.Ben));
        Assert.Equal(AdministrationError.None, await AllowExportAsync(_nodeAdmin));
        Assert.Equal(1L, await CountLogAsync(LoggedAction.AccountDataExported));
    }

    [Fact]
    public async Task Export_NeedsTheSecondFactor()
    {
        await Accounts.Care.SuspendAsync(_nodeAdmin, _test.Anna, "Spam", TestEnd);

        var request = new ConfirmedAccountRequest(_test.Anna.Value, "000000");
        AdministrationProblem problem = await _data.AllowExportAsync(_nodeAdmin, request, TestEnd);

        Assert.Equal(AdministrationError.WrongCode, problem.Error);
        Assert.Equal(0L, await CountLogAsync(LoggedAction.AccountDataExported));
    }

    [Fact]
    public async Task KeptMessages_CanBeDeletedLaterButOnlyOnceTheAccountIsGone()
    {
        ulong message = await _test.SendAsync(_test.Anna, "My story");
        ulong other = await _test.SendAsync(_test.Ben, "Another one");
        Assert.Equal(AdministrationError.NotFound, await DeleteMessagesAsync());

        await Accounts.Database.WriteAsync(
            connection => AccountArchive.Add(connection, _test.Anna, deletesMessages: false, Accounts.Clock.Now),
            TestEnd);
        Assert.Equal(AdministrationError.NotFound, await DeleteMessagesAsync());

        Accounts.Clock.Now += AccountArchive.Lifetime;
        await Accounts.Database.WriteAsync(
            connection => AccountArchive.Empty(connection, Accounts.Clock.Now),
            TestEnd);
        Assert.Equal("My story", (await _test.ReadAsync(_test.Ben, message)).Text);

        Assert.Equal(AdministrationError.None, await DeleteMessagesAsync());
        Assert.True((await _test.ReadAsync(_test.Ben, message)).IsDeleted);
        await Accounts.RemoveMessagesAsync(TestEnd);
        Assert.Equal("Another one", (await _test.ReadAsync(_test.Ben, other)).Text);
        Assert.Equal(1L, await Accounts.ReadAsync("SELECT COUNT(*) FROM messages WHERE text <> ''", TestEnd));
        Assert.Equal(1L, await CountLogAsync(LoggedAction.AccountMessagesDeleted));
    }

    private async Task<AdministrationError> AllowExportAsync(AccountId nodeAdmin)
    {
        var request = new ConfirmedAccountRequest(_test.Anna.Value, Accounts.ShowNextCode());
        return (await _data.AllowExportAsync(nodeAdmin, request, TestEnd)).Error;
    }

    private async Task<AdministrationError> DeleteMessagesAsync()
    {
        var request = new ConfirmedAccountRequest(_test.Anna.Value, Accounts.ShowNextCode());
        return (await _data.DeleteMessagesAsync(_nodeAdmin, request, TestEnd)).Error;
    }

    private async Task<long> CountLogAsync(LoggedAction action)
    {
        return (long)await Accounts.ReadAsync(
            $"SELECT COUNT(*) FROM action_log WHERE action = {(int)action} AND account_id = {_test.Anna.Value}",
            TestEnd);
    }
}
