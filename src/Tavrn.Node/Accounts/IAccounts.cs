using Tavrn.Hosting.Security;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Accounts;

/// <summary>What other parts of the Node may do with accounts.</summary>
internal interface IAccounts
{
    /// <summary>Tells whether the Node has at least one Node Admin. If not, it still has to be set up.</summary>
    Task<bool> HasNodeAdminAsync(CancellationToken cancellationToken);

    /// <summary>Creates the very first Node Admin.</summary>
    /// <param name="account">The new account.</param>
    /// <param name="serverName">
    /// The name of a first Server, which belongs to the Node Admin and is open for everyone on the Node. Nothing
    /// creates none.
    /// </param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    /// <returns>False if there already is one. Nothing is changed then.</returns>
    Task<bool> TryCreateFirstNodeAdminAsync(
        NewAccount account,
        string? serverName,
        CancellationToken cancellationToken);

    /// <summary>Tells whether someone new can have this username, see <see cref="Usernames.IsFree"/>.</summary>
    Task<bool> IsUsernameFreeAsync(string username, CancellationToken cancellationToken);

    /// <summary>Returns the invitation with this code, or nothing if it is wrong, used or expired.</summary>
    Task<NodeInvite?> FindInviteAsync(OneTimeCode code, CancellationToken cancellationToken);

    /// <summary>Shows the Server to which this code invites, or nothing if it is wrong, used or expired.</summary>
    Task<ServerPreview?> FindServerInviteAsync(OneTimeCode code, CancellationToken cancellationToken);

    /// <summary>Creates an account for someone who signs up. Whether they may do so is checked before.</summary>
    /// <param name="account">The new account.</param>
    /// <param name="isWaiting">True if a Node Admin still has to approve it.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    Task<SignUpResult> SignUpAsync(NewAccount account, bool isWaiting, CancellationToken cancellationToken);

    /// <summary>Creates an account with an invitation, which is used up by it. It never needs approval.</summary>
    /// <param name="account">The username must be the one of the invitation, if it has one.</param>
    /// <param name="invite">The code of the invitation.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    Task<SignUpResult> SignUpWithInviteAsync(
        NewAccount account,
        OneTimeCode invite,
        CancellationToken cancellationToken);

    /// <summary>
    /// Creates an account with an invitation to a Server, which it joins at once. Whether that is allowed, and that the
    /// person accepts the rules of the Server, is checked before.
    /// </summary>
    Task<SignUpResult> SignUpWithServerInviteAsync(
        NewAccount account,
        OneTimeCode invite,
        CancellationToken cancellationToken);
}
