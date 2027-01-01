using Tavrn.Node.Legal;

namespace Tavrn.Node.SignUp;

/// <summary>What the Node Admin decides about new accounts.</summary>
/// <param name="Mode">How people get an account.</param>
/// <param name="NeedsApproval">
/// Whether a Node Admin approves each account from open sign-up. Invited people never need it.
/// </param>
/// <param name="MinimumAge">In years. New users confirm that they are old enough.</param>
/// <param name="AllowsServerInvites">
/// Whether an invitation to a Server also lets people create an account. If so, the Servers decide together with the
/// Node Admins who gets in.
/// </param>
internal sealed record SignUpSettings(
    SignUpMode Mode,
    bool NeedsApproval,
    int MinimumAge,
    bool AllowsServerInvites = false)
{
    private const int LowestAge = 1;
    private const int HighestAge = 99;

    /// <summary>Used until the Node Admin chooses. No stranger can sign up with it.</summary>
    public static SignUpSettings Default { get; } =
        new(SignUpMode.InviteOnly, NeedsApproval: false, MinimumAge: 16);

    public bool IsAllowed()
    {
        return Enum.IsDefined(Mode) && MinimumAge is >= LowestAge and <= HighestAge;
    }

    /// <summary>Strangers must be able to read who runs the Node and which rules apply before they sign up.</summary>
    public bool FitsTo(LegalInformation legal)
    {
        return Mode != SignUpMode.Open || legal.IsComplete;
    }
}
