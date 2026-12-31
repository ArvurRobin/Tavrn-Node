namespace Tavrn.Node.Administration;

/// <summary>Sends a test email.</summary>
/// <param name="Recipient">Where it goes. The Node does not store it.</param>
internal sealed record TestMailRequest(string Recipient);
