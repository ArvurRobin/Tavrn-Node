using Tavrn.Node.Mail;

namespace Tavrn.Node.Administration;

/// <summary>A link for one person, to sign up or to choose a new login.</summary>
/// <param name="Code">
/// Belongs into the link, which the Node Admin passes on. The Node does not show it again. Nothing if the link was sent
/// by email, because nobody else needs it then.
/// </param>
/// <param name="Mail">What became of the email. Nothing if there was no address.</param>
internal sealed record CreatedLink(string? Code, MailResult? Mail);
