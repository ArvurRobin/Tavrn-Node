namespace Tavrn.Node.SignUp;

/// <summary>What the sign-up page needs to know before it asks for anything.</summary>
/// <param name="NodeName">The display name of the Node.</param>
/// <param name="Username">The name that a Node Admin has already chosen, if any.</param>
/// <param name="MinimumAge">In years.</param>
/// <param name="HasRules">Whether the Node has rules that must be accepted.</param>
/// <param name="NeedsApproval">Whether a Node Admin has to approve the account.</param>
/// <param name="Server">The Server to which the person was invited, if any.</param>
/// <param name="IsEncrypted">False shows a notice that others in the same network could read along.</param>
internal sealed record SignUpState(
    string NodeName,
    string? Username,
    int MinimumAge,
    bool HasRules,
    bool NeedsApproval,
    InvitingServer? Server,
    bool IsEncrypted);
