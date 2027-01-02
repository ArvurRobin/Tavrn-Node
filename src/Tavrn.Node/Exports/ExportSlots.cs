using Tavrn.Node.Accounts;

namespace Tavrn.Node.Exports;

/// <summary>
/// Lets only a few exports run at once, and one of each account, because the disk also has to serve everyone else.
/// </summary>
internal sealed class ExportSlots
{
    private const int MostAtOnce = 2;

    private readonly Lock _lock = new();
    private readonly HashSet<AccountId> _running = [];

    /// <summary>Runs an export if there is a place for it.</summary>
    /// <param name="account">Whose data it is, or who exports a Server.</param>
    /// <param name="run">The export.</param>
    /// <returns>False if the person has to try again later.</returns>
    public async Task<bool> TryRunAsync(AccountId account, Func<Task> run)
    {
        lock (_lock)
        {
            if (_running.Count >= MostAtOnce || !_running.Add(account))
            {
                return false;
            }
        }

        try
        {
            await run();
            return true;
        }
        finally
        {
            lock (_lock)
            {
                _running.Remove(account);
            }
        }
    }
}
