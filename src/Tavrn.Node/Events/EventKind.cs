namespace Tavrn.Node.Events;

/// <summary>What has changed. The numbers are stored in the database, so they never change.</summary>
internal enum EventKind
{
    /// <summary>The name or the role of an account.</summary>
    AccountChanged = 1,

    /// <summary>An account was logged in or out on a device.</summary>
    SessionsChanged = 2,
}
