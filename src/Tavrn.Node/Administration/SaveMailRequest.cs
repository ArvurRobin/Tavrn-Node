using Tavrn.Node.Mail;

namespace Tavrn.Node.Administration;

/// <summary>Changes how the Node sends emails.</summary>
/// <param name="Settings">Everything except for the password.</param>
/// <param name="Password">Empty keeps the stored one, as long as the login and the mail server stay the same.</param>
/// <param name="Code">
/// Confirms the change with the second factor. Links for a new login go through this mail server, so whoever chooses it
/// could take over accounts.
/// </param>
internal sealed record SaveMailRequest(MailSettings Settings, string Password, string Code);
