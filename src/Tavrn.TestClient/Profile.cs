namespace Tavrn.TestClient;

/// <summary>What the test client remembers about one Node between two runs.</summary>
internal sealed record Profile
{
    /// <summary>The fingerprint of the Node's key that the user has confirmed.</summary>
    public string? NodeKey { get; set; }

    /// <summary>Proves who is logged in, so the file must stay private.</summary>
    public string? SessionKey { get; set; }

    /// <summary>The list of events to which the next number belongs.</summary>
    public byte[]? EventLogId { get; set; }

    /// <summary>The last event that was shown.</summary>
    public ulong LastEventId { get; set; }

    /// <summary>Leaves out the content, so that the session key cannot be shown by accident.</summary>
    public override string ToString()
    {
        return nameof(Profile);
    }
}
