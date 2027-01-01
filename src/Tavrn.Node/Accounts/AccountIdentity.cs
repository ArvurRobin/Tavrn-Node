namespace Tavrn.Node.Accounts;

/// <summary>What the apps of an account show about it.</summary>
/// <param name="Id">Never changes.</param>
/// <param name="Username">Its current name.</param>
/// <param name="IsNodeAdmin">Whether the account runs the Node.</param>
/// <param name="HidesOnlineStatus">Whether it looks offline to others.</param>
internal sealed record AccountIdentity(AccountId Id, string Username, bool IsNodeAdmin, bool HidesOnlineStatus = false);
