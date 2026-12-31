using System.Net;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>Logs people in with username, password and second factor.</summary>
internal sealed class NodeLogin
{
    // Families and offices share one address. Above all, it limits how much work strangers can cause with passwords,
    // whose protection is slow on purpose.
    private const int MostTriesPerAddress = 60;

    private static readonly TimeSpan s_period = TimeSpan.FromMinutes(15);

    private readonly Database _database;
    private readonly PasswordHasher _passwords;
    private readonly SecondFactor _secondFactor;
    private readonly Sessions _sessions;
    private readonly AddressLimit _addressLimit;
    private readonly LoginDelay _delay;

    public NodeLogin(
        Database database,
        PasswordHasher passwords,
        SecondFactor secondFactor,
        Sessions sessions,
        TimeProvider time)
    {
        _database = database;
        _passwords = passwords;
        _secondFactor = secondFactor;
        _sessions = sessions;
        _addressLimit = new AddressLimit(MostTriesPerAddress, s_period, time);
        _delay = new LoginDelay(time);
    }

    /// <summary>Checks everything and logs the device in.</summary>
    /// <returns>The key for the device, or the reason why there is none.</returns>
    public async Task<(LoginProblem Problem, SessionKey? Key)> LogInAsync(
        LoginRequest request,
        IPAddress address,
        CancellationToken cancellationToken)
    {
        if (!_addressLimit.TryCount(address))
        {
            return (new LoginProblem(LoginError.TooManyTries, s_period), null);
        }

        if (!Username.IsAllowed(request.Username) || request.Password.Length > PasswordRules.LongestLength)
        {
            // No account can have these, and anyone may know that.
            return (new LoginProblem(LoginError.WrongLogin), null);
        }

        if (!_delay.TryBegin(request.Username, out TimeSpan wait))
        {
            return (new LoginProblem(LoginError.TooManyTries, wait), null);
        }

        LoginRow? account = await _database.ReadAsync(
            connection => AccountStore.FindLogin(connection, request.Username),
            cancellationToken);
        bool isRight = await _passwords.MatchesAsync(request.Password, account?.PasswordHash, cancellationToken);
        return isRight
            ? await ConfirmAsync(request, account!, cancellationToken)
            : (new LoginProblem(LoginError.WrongLogin), null);
    }

    /// <summary>The password is right, so the second factor decides.</summary>
    private async Task<(LoginProblem Problem, SessionKey? Key)> ConfirmAsync(
        LoginRequest request,
        LoginRow account,
        CancellationToken cancellationToken)
    {
        (LoginProblem problem, SessionKey? key) = await _database.WriteAsync(
            connection => Decide(connection, request, account),
            cancellationToken);

        if (problem.Error != LoginError.WrongLogin)
        {
            _delay.Forget(request.Username);
        }

        return (problem, key);
    }

    /// <summary>Uses up the code and starts the session within one change.</summary>
    private (LoginProblem Problem, SessionKey? Key) Decide(
        SqliteConnection connection,
        LoginRequest request,
        LoginRow account)
    {
        // Read again inside the change: the password may have been changed, or the account removed, meanwhile.
        LoginRow? current = AccountStore.FindLogin(connection, request.Username);
        if (current is null
            || current.Id != account.Id
            || !current.PasswordHash.AsSpan().SequenceEqual(account.PasswordHash))
        {
            return (new LoginProblem(LoginError.WrongLogin), null);
        }

        LoginProblem obstacle = FindObstacle(current);
        if (obstacle.Error != LoginError.None)
        {
            // Only the owner learns about it, so the code has to be right as well.
            bool isRight = _secondFactor.Matches(connection, current.Id, request.Code);
            return (isRight ? obstacle : new LoginProblem(LoginError.WrongLogin), null);
        }

        return _secondFactor.TryUse(connection, current.Id, request.Code)
            ? (LoginProblem.None, _sessions.Start(connection, current.Id, request.DeviceName))
            : (new LoginProblem(LoginError.WrongLogin), null);
    }

    /// <summary>Returns what a Node Admin has decided against a login, if anything.</summary>
    private static LoginProblem FindObstacle(LoginRow account)
    {
        if (account.IsWaiting)
        {
            return new LoginProblem(LoginError.WaitingForApproval);
        }

        return account.SuspensionReason is null
            ? LoginProblem.None
            : new LoginProblem(LoginError.Suspended, Reason: account.SuspensionReason);
    }
}
