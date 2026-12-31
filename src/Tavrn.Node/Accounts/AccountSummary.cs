namespace Tavrn.Node.Accounts;

/// <summary>An account as Node Admins see it.</summary>
/// <param name="AccountId">The number of the account, see <see cref="Accounts.AccountId"/>.</param>
/// <param name="Username">Its current name.</param>
/// <param name="CreatedAt">Milliseconds since 1970, UTC.</param>
/// <param name="IsNodeAdmin">Whether the account runs the Node.</param>
/// <param name="HasEmail">The address itself is not shown, because Node Admins do not need it.</param>
/// <param name="HasLogin">False after a reset, until the owner has chosen a new password.</param>
/// <param name="SuspendedAt">Nothing unless the account is suspended. Milliseconds since 1970, UTC.</param>
/// <param name="SuspensionReason">What the owner sees when trying to log in.</param>
/// <param name="DeletedAt">Nothing unless the account is in the archive. Milliseconds since 1970, UTC.</param>
internal sealed record AccountSummary(
    long AccountId,
    string Username,
    long CreatedAt,
    bool IsNodeAdmin,
    bool HasEmail,
    bool HasLogin,
    long? SuspendedAt,
    string? SuspensionReason,
    long? DeletedAt);
