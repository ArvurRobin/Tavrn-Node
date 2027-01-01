using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Chat;

/// <summary>
/// Limits how many messages one person and one Server can send: some at once, and then a steady number per second.
/// </summary>
internal sealed class MessageLimits
{
    /// <summary>For one person, counted over all Servers.</summary>
    public const int MostAtOnce = 5;

    private const int PerSecond = 1;

    private readonly RateLimit<AccountId> _accounts;
    private readonly RateLimit<ServerNumber> _servers;

    public MessageLimits(TimeProvider time)
    {
        _accounts = new RateLimit<AccountId>(time);
        _servers = new RateLimit<ServerNumber>(time);
    }

    /// <summary>Counts a message of one person.</summary>
    /// <returns>How long to wait, or zero if the message was counted.</returns>
    public TimeSpan Count(AccountId account)
    {
        return _accounts.Count(account, MostAtOnce, PerSecond);
    }

    /// <summary>Counts a message on a Server.</summary>
    /// <param name="server">Which Server.</param>
    /// <param name="mostAtOnce">What the Server can receive at once.</param>
    /// <param name="perSecond">What it can receive after that.</param>
    /// <returns>How long to wait, or zero if the message was counted.</returns>
    public TimeSpan Count(ServerNumber server, long mostAtOnce, long perSecond)
    {
        return _servers.Count(server, mostAtOnce, perSecond);
    }
}
