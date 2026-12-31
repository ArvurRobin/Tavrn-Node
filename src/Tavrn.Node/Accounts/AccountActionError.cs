namespace Tavrn.Node.Accounts;

/// <summary>Why an action of a Node Admin was refused.</summary>
internal enum AccountActionError
{
    None,

    /// <summary>Whoever tried it is not a Node Admin.</summary>
    NotAllowed,

    /// <summary>There is no such account, or it does not wait for approval any more.</summary>
    NotFound,

    InvalidUsername,
    UsernameTaken,
}
