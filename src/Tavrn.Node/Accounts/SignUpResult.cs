namespace Tavrn.Node.Accounts;

/// <summary>What became of an attempt to sign up.</summary>
internal enum SignUpResult
{
    Created,

    /// <summary>Someone else has or had the username, or a Node Admin keeps it for someone.</summary>
    UsernameTaken,

    /// <summary>The invitation was used or expired in the meantime.</summary>
    InvalidInvite,
}
