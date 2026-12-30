namespace Tavrn.Node;

/// <summary>
/// The content of settings.json: only what the Node needs before its database opens. Everything else,
/// including the settings of each Server, is stored in the database and changed in the app.
/// </summary>
internal sealed class NodeSettings
{
    private const int FewestLogDays = 1;
    private const int MostLogDays = 365;
    private const int LowestPort = 1;
    private const int HighestPort = 65_535;

    /// <summary>The port for apps and browsers.</summary>
    public int Port { get; set; } = 8080;

    /// <summary>Files of the technical log older than this many days are deleted.</summary>
    public int KeepLogDays { get; set; } = 14;

    /// <summary>Returns what is wrong with the values, or nothing if they can be used.</summary>
    public string? FindProblem()
    {
        if (KeepLogDays is < FewestLogDays or > MostLogDays)
        {
            return $"keepLogDays must be between {FewestLogDays} and {MostLogDays}.";
        }

        if (Port is < LowestPort or > HighestPort)
        {
            return $"port must be between {LowestPort} and {HighestPort}.";
        }

        return null;
    }
}
