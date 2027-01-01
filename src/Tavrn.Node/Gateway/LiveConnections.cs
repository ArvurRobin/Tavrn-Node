using Google.Protobuf;
using Tavrn.Node.Accounts;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>Knows every live connection, and hands events to the ones they concern.</summary>
internal sealed class LiveConnections : IDisposable
{
    /// <summary>Protects the memory of the Node. A small one never gets near it.</summary>
    public const int MostInTotal = 5000;

    /// <summary>One for each device on which someone can be logged in at the same time.</summary>
    public const int MostPerAccount = 50;

    // Stands for an account without connections, and is never filled.
    private static readonly List<LiveConnection> s_none = [];

    private readonly Lock _lock = new();

    // Taken while events are turned into messages. Whoever connects in that moment waits, because the messages are only
    // made for those who are already there.
    private readonly SemaphoreSlim _handingOut = new(1);
    private readonly Dictionary<AccountId, List<LiveConnection>> _byAccount = [];
    private int _count;
    private bool _isClosed;

    // Every event up to this one has been handed to all connections that follow events.
    private long _lastEventId;

    /// <summary>
    /// Tells that an account has connected its first device or lost its last one. Whoever listens must be quick,
    /// because this runs under the lock.
    /// </summary>
    public event Action? AccountsChanged;

    /// <summary>
    /// Adds a connection that has just been opened. It gets no events yet, see <see cref="FollowAsync"/>.
    /// </summary>
    /// <returns>False if there are too many, or if the Node is stopping.</returns>
    public bool TryAdd(LiveConnection connection)
    {
        lock (_lock)
        {
            if (!HasRoom(connection.Session.Account))
            {
                return false;
            }

            if (!_byAccount.TryGetValue(connection.Session.Account, out List<LiveConnection>? connections))
            {
                connections = new List<LiveConnection>(capacity: 1);
                _byAccount.Add(connection.Session.Account, connections);
                AccountsChanged?.Invoke();
            }

            connections.Add(connection);
            _count++;
            return true;
        }
    }

    /// <summary>
    /// Tells whether another connection would be accepted right now. This saves the work of opening one that would be
    /// refused anyway.
    /// </summary>
    public bool CanAdd(AccountId account)
    {
        lock (_lock)
        {
            return HasRoom(account);
        }
    }

    public void Remove(LiveConnection connection)
    {
        lock (_lock)
        {
            if (_byAccount.TryGetValue(connection.Session.Account, out List<LiveConnection>? connections)
                && connections.Remove(connection))
            {
                _count--;
                if (connections.Count == 0)
                {
                    _byAccount.Remove(connection.Session.Account);
                    AccountsChanged?.Invoke();
                }
            }
        }
    }

    /// <summary>From now on, the connection gets every new event that concerns its account.</summary>
    /// <returns>The last event that it does not get this way.</returns>
    public async Task<long> FollowAsync(LiveConnection connection, CancellationToken cancellationToken)
    {
        await _handingOut.WaitAsync(cancellationToken);
        try
        {
            // Under the same lock as handing out events, so that none can slip in between the number and the start.
            lock (_lock)
            {
                connection.FollowsEvents = true;
                return _lastEventId;
            }
        }
        finally
        {
            _handingOut.Release();
        }
    }

    /// <summary>
    /// Returns who follows events at the moment. Nobody new is added until <see cref="EndHandOut"/>, which the caller
    /// must call.
    /// </summary>
    public async Task<IReadOnlySet<AccountId>> StartHandOutAsync(CancellationToken cancellationToken)
    {
        await _handingOut.WaitAsync(cancellationToken);
        lock (_lock)
        {
            var accounts = new HashSet<AccountId>(_byAccount.Count);
            foreach ((AccountId account, List<LiveConnection> connections) in _byAccount)
            {
                if (connections.Exists(connection => connection.FollowsEvents))
                {
                    accounts.Add(account);
                }
            }

            return accounts;
        }
    }

    public void EndHandOut()
    {
        _handingOut.Release();
    }

    /// <summary>Hands out events in their order.</summary>
    /// <param name="events">For each event, whom it concerns and the finished message.</param>
    /// <param name="lastEventId">The number of the last one, also if nobody can see it.</param>
    public void HandOut(IReadOnlyList<(AccountId Account, byte[] Message)> events, long lastEventId)
    {
        lock (_lock)
        {
            foreach ((AccountId account, byte[] message) in events)
            {
                foreach (LiveConnection connection in Find(account))
                {
                    if (connection.FollowsEvents)
                    {
                        connection.Send(message);
                    }
                }
            }

            _lastEventId = lastEventId;
        }
    }

    /// <summary>Answers a sign of life with the number of the last event that the app has got.</summary>
    public void SendSignOfLife(LiveConnection connection)
    {
        // Under the same lock as handing out events. Otherwise the number could overtake an event, and the app would
        // believe that it has seen it.
        lock (_lock)
        {
            connection.Send(CreateSignOfLife(_lastEventId));
        }
    }

    /// <summary>Returns every account with an open connection.</summary>
    public IReadOnlySet<AccountId> ListAccounts()
    {
        lock (_lock)
        {
            return new HashSet<AccountId>(_byAccount.Keys);
        }
    }

    /// <summary>Sends something that is not an event, and that nobody has to get later.</summary>
    /// <param name="accounts">Who gets it, on all devices that are connected.</param>
    /// <param name="message">The finished message.</param>
    /// <param name="except">A device that already knows it, or nothing.</param>
    public void Send(IReadOnlyCollection<AccountId> accounts, byte[] message, LiveConnection? except = null)
    {
        lock (_lock)
        {
            foreach (AccountId account in accounts)
            {
                foreach (LiveConnection connection in Find(account))
                {
                    if (connection.FollowsEvents && connection != except)
                    {
                        connection.Send(message);
                    }
                }
            }
        }
    }

    /// <summary>Returns the open connections of one account.</summary>
    public LiveConnection[] List(AccountId account)
    {
        lock (_lock)
        {
            return [.. Find(account)];
        }
    }

    /// <summary>Returns all open connections.</summary>
    public List<LiveConnection> ListAll()
    {
        lock (_lock)
        {
            var all = new List<LiveConnection>(_count);
            foreach (List<LiveConnection> connections in _byAccount.Values)
            {
                all.AddRange(connections);
            }

            return all;
        }
    }

    /// <summary>Accepts no further connections and says goodbye to all, because the Node stops.</summary>
    public void Close()
    {
        lock (_lock)
        {
            _isClosed = true;
        }

        foreach (LiveConnection connection in ListAll())
        {
            connection.SayGoodbye(GoodbyeReason.NodeStopping);
        }
    }

    public void Dispose()
    {
        _handingOut.Dispose();
    }

    public static byte[] CreateSignOfLife(long lastEventId)
    {
        var sign = new NodeSignOfLife { LastEventId = (ulong)lastEventId };
        return new NodeMessage { Signal = new NodeSignal { SignOfLife = sign } }.ToByteArray();
    }

    private bool HasRoom(AccountId account)
    {
        return !_isClosed && _count < MostInTotal && Find(account).Count < MostPerAccount;
    }

    private List<LiveConnection> Find(AccountId account)
    {
        return _byAccount.GetValueOrDefault(account) ?? s_none;
    }
}
