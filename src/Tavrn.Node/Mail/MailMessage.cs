namespace Tavrn.Node.Mail;

/// <summary>An email that the Node sends. Always plain text, so nothing in it can track the reader.</summary>
/// <param name="Recipient">Must be allowed, see <see cref="EmailAddress"/>.</param>
/// <param name="Subject">One line.</param>
/// <param name="Text">Can have several lines.</param>
internal sealed record MailMessage(string Recipient, string Subject, string Text)
{
    /// <summary>Hides the content, because it can contain a code that opens an account.</summary>
    public override string ToString()
    {
        return "hidden";
    }
}
