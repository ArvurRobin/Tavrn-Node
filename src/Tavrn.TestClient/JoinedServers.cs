using System.Collections.Concurrent;
using Google.Protobuf;
using Tavrn.Protocol.Messages;

namespace Tavrn.TestClient;

/// <summary>The Servers of the user, and the one that the commands are about.</summary>
internal sealed class JoinedServers
{
    // Events arrive while the user types.
    private readonly ConcurrentDictionary<ByteString, string> _names = new();

    /// <summary>The ID of the chosen Server, or nothing.</summary>
    public ByteString? Chosen { get; private set; }

    /// <summary>Replaces everything known before.</summary>
    public void Set(IEnumerable<JoinedServer> servers)
    {
        _names.Clear();
        foreach (JoinedServer server in servers)
        {
            Add(server.Server);
        }
    }

    /// <summary>Adds a Server, or takes over its new name. Without a chosen one, it becomes the chosen one.</summary>
    public void Add(Server server)
    {
        _names[server.ServerId] = server.Name;
        Chosen ??= server.ServerId;
    }

    /// <summary>Forgets a Server and returns its name.</summary>
    public string Remove(ByteString server)
    {
        if (Chosen == server)
        {
            Chosen = null;
        }

        return _names.TryRemove(server, out string? name) ? name : "unknown";
    }

    public string FindName(ByteString server)
    {
        return _names.GetValueOrDefault(server, "unknown");
    }

    /// <returns>False if the user has not joined a Server with this name.</returns>
    public bool TryChoose(string name)
    {
        foreach ((ByteString server, string known) in _names)
        {
            if (known.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                Chosen = server;
                return true;
            }
        }

        return false;
    }
}
