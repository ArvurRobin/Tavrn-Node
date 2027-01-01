namespace Tavrn.Node.Events;

/// <summary>What has changed. The numbers are stored in the database, so they never change.</summary>
internal enum EventKind
{
    /// <summary>The name or the role of an account.</summary>
    AccountChanged = 1,

    /// <summary>An account was logged in or out on a device.</summary>
    SessionsChanged = 2,

    /// <summary>The Server itself, or whether someone is still a member of it.</summary>
    ServerChanged = 3,

    /// <summary>The channels of a Server, or what members may do there.</summary>
    AccessChanged = 4,

    /// <summary>The roles or groups of a Server.</summary>
    RolesChanged = 5,

    /// <summary>A member of a Server. The item is the account.</summary>
    MemberChanged = 6,

    /// <summary>Someone has applied for a Server, or an application was answered.</summary>
    ApplicationsChanged = 7,

    /// <summary>An application was refused. Only the person who has applied learns about it.</summary>
    ApplicationRefused = 8,
}
