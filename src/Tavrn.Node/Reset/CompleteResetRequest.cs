namespace Tavrn.Node.Reset;

/// <summary>Last step: everything together. The Node has kept nothing in between.</summary>
internal sealed record CompleteResetRequest(
    string ResetCode,
    string Password,
    byte[] Ticket,
    string AuthenticatorCode);
