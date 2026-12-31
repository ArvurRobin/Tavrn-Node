using Tavrn.Hosting.Security;

namespace Tavrn.Node.Accounts;

/// <summary>Everything needed to create an account whose second factor has already been confirmed.</summary>
/// <param name="Username">Must follow the rules in <see cref="Accounts.Username"/>.</param>
/// <param name="Password">Must follow <see cref="PasswordRules"/>.</param>
/// <param name="Authenticator">Stays with the caller, who wipes it.</param>
/// <param name="UsedStep">The step of the code that confirmed the authenticator, so it cannot be used again.</param>
/// <param name="BackupCodes">Only their hashes are stored.</param>
internal sealed record NewAccount(
    string Username,
    string Password,
    AuthenticatorSecret Authenticator,
    long UsedStep,
    IReadOnlyList<OneTimeCode> BackupCodes);
