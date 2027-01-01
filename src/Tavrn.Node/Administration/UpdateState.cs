using Tavrn.Node.Updates;

namespace Tavrn.Node.Administration;

/// <summary>What the page for Node Admins shows about updates.</summary>
/// <param name="Settings">What the Node Admins have chosen.</param>
/// <param name="Version">The version that runs.</param>
/// <param name="IsPossible">False if this Node cannot install any updates.</param>
/// <param name="Status">What the Node knows about new versions.</param>
/// <param name="FailedVersion">The last version that did not work here.</param>
internal sealed record UpdateState(
    UpdateSettings Settings,
    string Version,
    bool IsPossible,
    UpdateStatus Status,
    string? FailedVersion);
