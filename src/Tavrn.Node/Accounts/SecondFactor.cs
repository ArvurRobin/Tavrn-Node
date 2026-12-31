using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Checks the second factor: a code of the authenticator app, or a backup code. Each works only once.
/// </summary>
internal sealed class SecondFactor
{
    private readonly Database _database;
    private readonly AuthenticatorSafe _safe;
    private readonly TimeProvider _time;

    // Separate from the one of the login. Otherwise strangers who guess there could stop the owner from making changes.
    private readonly LoginDelay _delay;

    public SecondFactor(Database database, NodeKeys keys, TimeProvider time)
    {
        _database = database;
        _safe = new AuthenticatorSafe(keys);
        _time = time;
        _delay = new LoginDelay(time);
    }

    /// <summary>Checks a code within a change, and uses it up.</summary>
    /// <param name="connection">The connection of the change, so that nobody can use the code twice.</param>
    /// <param name="account">Whose code it should be.</param>
    /// <param name="code">What the person entered.</param>
    public bool TryUse(SqliteConnection connection, AccountId account, string code)
    {
        if (OneTimeCode.TryRead(code, out OneTimeCode? backupCode))
        {
            return SecondFactorStore.UseBackupCode(connection, account, backupCode);
        }

        if (!MatchesAuthenticator(connection, account, code, out long usedStep))
        {
            return false;
        }

        SecondFactorStore.SetLastUsedStep(connection, account, usedStep);
        return true;
    }

    /// <summary>
    /// Checks a code without using it up, for logins that are refused anyway. Otherwise someone could lose all backup
    /// codes that way.
    /// </summary>
    public bool Matches(SqliteConnection connection, AccountId account, string code)
    {
        return OneTimeCode.TryRead(code, out OneTimeCode? backupCode)
            ? SecondFactorStore.HasBackupCode(connection, account, backupCode)
            : MatchesAuthenticator(connection, account, code, out _);
    }

    /// <summary>
    /// Makes a sensitive change to the account of someone who is logged in, but only together with a valid code.
    /// </summary>
    /// <param name="account">Whose account it is.</param>
    /// <param name="code">What the person entered.</param>
    /// <param name="change">Makes the change. Only called with a valid code.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <param name="wasHandled">
    /// Tells whether an earlier copy of the same request was already handled. Its code is used up then, so it is not
    /// checked again and nothing is changed.
    /// </param>
    public async Task<Confirmation> ConfirmAsync(
        AccountId account,
        string code,
        Action<SqliteConnection> change,
        CancellationToken cancellationToken,
        Func<SqliteConnection, bool>? wasHandled = null)
    {
        string name = account.ToString();
        if (!_delay.TryBegin(name, out TimeSpan wait))
        {
            return new Confirmation(IsConfirmed: false, wait);
        }

        bool isConfirmed = await _database.WriteAsync(
            connection =>
            {
                if (wasHandled?.Invoke(connection) == true)
                {
                    return true;
                }

                if (!TryUse(connection, account, code))
                {
                    return false;
                }

                change(connection);
                return true;
            },
            cancellationToken);

        if (isConfirmed)
        {
            _delay.Forget(name);
        }

        return new Confirmation(isConfirmed, TimeSpan.Zero);
    }

    private bool MatchesAuthenticator(SqliteConnection connection, AccountId account, string code, out long usedStep)
    {
        usedStep = 0;
        AuthenticatorRow? row = SecondFactorStore.ReadAuthenticator(connection, account);
        if (row is null || !_safe.TryOpen(row.SealedSecret, account, out AuthenticatorSecret? authenticator))
        {
            return false;
        }

        using (authenticator)
        {
            return authenticator.TryUse(code, _time.GetUtcNow(), row.LastUsedStep, out usedStep);
        }
    }
}
