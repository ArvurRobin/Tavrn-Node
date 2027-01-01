using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>What people see about their own account.</summary>
/// <param name="Username">Their name on the Node.</param>
/// <param name="NextUsernameChange">
/// From when on they can change their username again. Milliseconds since 1970, UTC. Nothing if they can do so now.
/// </param>
/// <param name="NodeName">The display name of the Node.</param>
/// <param name="IsNodeAdmin">Whether they can open the page for Node Admins.</param>
/// <param name="Email">Their confirmed email address, or nothing.</param>
/// <param name="CanAddEmail">Whether the Node can send emails, which confirming an address needs.</param>
/// <param name="BackupCodeCount">How many unused backup codes are left.</param>
/// <param name="CurrentSessionId">The session that asks.</param>
/// <param name="Sessions">All devices on which they are logged in.</param>
/// <param name="AccountId">See <see cref="Accounts.AccountId"/>.</param>
internal sealed record AccountState(
    string Username,
    long? NextUsernameChange,
    string NodeName,
    bool IsNodeAdmin,
    string? Email,
    bool CanAddEmail,
    long BackupCodeCount,
    long CurrentSessionId,
    IReadOnlyList<SessionInfo> Sessions,
    long AccountId);
