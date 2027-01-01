using Tavrn.Hosting.Updates;

namespace Tavrn.Node;

/// <summary>What the program reports to the system when it ends.</summary>
internal static class ExitCode
{
    public const int Success = 0;

    /// <summary>Starting again may help, for example once another program has freed the port.</summary>
    public const int Failure = 1;

    /// <summary>
    /// Starting again cannot help until a person has changed something. The Linux service does not try again then.
    /// </summary>
    public const int NeedsAttention = 2;

    /// <summary>Only for the starter: another version is prepared and should run now.</summary>
    public const int Update = StarterLink.UpdateExitCode;
}
