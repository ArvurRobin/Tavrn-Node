namespace Tavrn.Node.Accounts;

/// <summary>Why an action of a Node Admin was refused.</summary>
internal enum AccountActionError
{
    None,

    /// <summary>Whoever tried it is not a Node Admin.</summary>
    NotAllowed,

    /// <summary>There is no such account or invitation, or it is not in the right state any more.</summary>
    NotFound,

    InvalidUsername,
    UsernameTaken,
    InvalidEmail,

    /// <summary>The account is not a member of the Server.</summary>
    NotAMember,

    /// <summary>The action needs a reason, which must not be too long.</summary>
    InvalidReason,

    /// <summary>Node Admins cannot do this to themselves, so there is always one who can still log in.</summary>
    OwnAccount,

    /// <summary>The code that should confirm the action is wrong or was used before.</summary>
    WrongCode,

    /// <summary>Too many wrong codes. The next try is only possible after a waiting time.</summary>
    TooManyTries,
}
