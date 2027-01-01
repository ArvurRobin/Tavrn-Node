using Tavrn.Node.Accounts;

namespace Tavrn.Node.Presence;

/// <summary>
/// Knows which accounts others see as online. It is only kept in memory. <see cref="PresenceFeed"/> keeps it up to
/// date.
/// </summary>
internal sealed class OnlineStatus
{
    private readonly Lock _lock = new();
    private readonly HashSet<AccountId> _visible = [];

    /// <summary>Returns those of the accounts that are visible as online.</summary>
    public List<AccountId> FindOnline(IEnumerable<AccountId> accounts)
    {
        lock (_lock)
        {
            return [.. accounts.Where(_visible.Contains)];
        }
    }

    /// <summary>Compares who is visible now with what is known.</summary>
    /// <returns>Who was not visible before, and who is not any more.</returns>
    public (List<AccountId> Online, List<AccountId> Offline) Compare(IReadOnlySet<AccountId> visible)
    {
        lock (_lock)
        {
            return (
                [.. visible.Where(account => !_visible.Contains(account))],
                [.. _visible.Where(account => !visible.Contains(account))]);
        }
    }

    /// <summary>Replaces who is visible as online.</summary>
    public void Set(IReadOnlySet<AccountId> visible)
    {
        lock (_lock)
        {
            _visible.Clear();
            _visible.UnionWith(visible);
        }
    }
}
