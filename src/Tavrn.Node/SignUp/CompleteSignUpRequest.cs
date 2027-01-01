namespace Tavrn.Node.SignUp;

/// <summary>Last step: everything together. The Node has kept nothing in between.</summary>
internal sealed record CompleteSignUpRequest(
    string InviteCode,
    string Username,
    string Password,
    bool ConfirmsAge,
    bool AcceptsRules,
    bool AcceptsServerRules,
    byte[] Ticket,
    string AuthenticatorCode);
