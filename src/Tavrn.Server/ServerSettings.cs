namespace Tavrn.Server;

/// <summary>
/// The content of settings.json: only what the Server needs before its database opens. Everything else is
/// stored in the database and changed in the app.
/// </summary>
internal sealed class ServerSettings
{
    private const int FewestLogDays = 1;
    private const int MostLogDays = 365;

    /// <summary>Files of the technical log older than this many days are deleted.</summary>
    public int KeepLogDays { get; set; } = 14;

    /// <summary>Returns what is wrong with the values, or nothing if they can be used.</summary>
    public string? FindProblem()
    {
        if (KeepLogDays is < FewestLogDays or > MostLogDays)
        {
            return $"keepLogDays must be between {FewestLogDays} and {MostLogDays}.";
        }

        return null;
    }
}
