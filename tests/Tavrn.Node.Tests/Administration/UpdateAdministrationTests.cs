using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Tests.Accounts;
using Tavrn.Node.Tests.Updates;
using Tavrn.Node.Updates;
using Xunit;

namespace Tavrn.Node.Tests.Administration;

public sealed class UpdateAdministrationTests : IAsyncLifetime
{
    private readonly TestUpdates _test = new();
    private UpdateAdministration _administration = null!;
    private Session _nodeAdmin = null!;

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    private TestAccounts Accounts => _test.Node.Accounts;

    public async ValueTask InitializeAsync()
    {
        await _test.OpenAsync();
        _administration = new UpdateAdministration(
            Accounts.Database,
            _test.Updates,
            Accounts.SecondFactor,
            _test.Lifetime,
            Accounts.Clock);
        AccountId robin = await Accounts.SignUpAsync("Robin", TestEnd);
        _nodeAdmin = await Accounts.StartSessionAsync(robin, TestEnd);
    }

    public ValueTask DisposeAsync()
    {
        return _test.DisposeAsync();
    }

    [Theory]
    [InlineData((int)UpdateMode.Auto, 0, true)]
    [InlineData((int)UpdateMode.Off, 23, true)]
    [InlineData((int)UpdateMode.Auto, 24, false)]
    [InlineData(9, 4, false)]
    public async Task Save_KeepsOnlyAllowedSettings(int mode, int hour, bool isAllowed)
    {
        var settings = new UpdateSettings((UpdateMode)mode, hour);
        AdministrationError error = isAllowed ? AdministrationError.None : AdministrationError.InvalidUpdateSettings;

        Assert.Equal(error, await _administration.SaveAsync(_nodeAdmin, settings, TestEnd));

        UpdateSettings expected = isAllowed ? settings : UpdateSettings.Default;
        Assert.Equal(expected, (await _administration.ReadAsync(TestEnd)).Settings);
    }

    [Fact]
    public async Task Install_NeedsTheShownVersionAndACode()
    {
        _test.Releases.Publish("2.0.0");
        Assert.Equal(AdministrationError.NoUpdate, await InstallAsync("2.0.0", Accounts.ShowNextCode()));

        UpdateState state = await _administration.CheckAsync(TestEnd);
        Assert.Equal((true, "2.0.0"), (state.IsPossible, state.Status.NewVersion));
        Assert.Equal(AdministrationError.NoUpdate, await InstallAsync("2.0.1", Accounts.ShowNextCode()));
        Assert.Equal(AdministrationError.WrongCode, await InstallAsync("2.0.0", "000000"));
        Assert.False(_test.Lifetime.ApplicationStopping.IsCancellationRequested);

        Assert.Equal(AdministrationError.None, await InstallAsync("2.0.0", Accounts.ShowNextCode()));
        while (!_test.Lifetime.ApplicationStopping.IsCancellationRequested)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(5), TestEnd);
        }

        Assert.Equal(new Version(2, 0, 0), _test.Updates.Prepared);
        Assert.Equal("2.0.0", await Accounts.ReadAsync("SELECT subject FROM action_log WHERE action = 86", TestEnd));
    }

    private async Task<AdministrationError> InstallAsync(string version, string code)
    {
        var request = new InstallUpdateRequest(version, code);
        return (await _administration.InstallAsync(_nodeAdmin, request, TestEnd)).Error;
    }
}
