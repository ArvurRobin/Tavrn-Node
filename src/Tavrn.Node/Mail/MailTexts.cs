using Tavrn.Hosting.Security;

namespace Tavrn.Node.Mail;

/// <summary>The texts of all emails that the Node sends.</summary>
internal static class MailTexts
{
    /// <param name="recipient">The address of the invited person.</param>
    /// <param name="nodeName">The display name of the Node.</param>
    /// <param name="nodeAddress">See <see cref="MailSettings.NodeAddress"/>.</param>
    /// <param name="code">The code of the invitation.</param>
    /// <param name="lifetime">How long the invitation works.</param>
    public static MailMessage Invite(
        string recipient,
        string nodeName,
        string nodeAddress,
        OneTimeCode code,
        TimeSpan lifetime)
    {
        return new MailMessage(recipient, $"Your invitation to {nodeName}", $"""
            Hello,

            you are invited to {nodeName}, a place to chat that runs on Tavrn. Create your account here:

            {nodeAddress}/sign-up/#invite={code.Reveal()}

            The link is only for you. It works once, within the next {lifetime.TotalDays:0} days.

            If you do not want to join, you need not do anything. The invitation and your email address are then deleted
            from the Node when the link expires. Who runs the Node and what it stores is explained here:

            {nodeAddress}/legal
            """);
    }

    /// <inheritdoc cref="Invite" />
    public static MailMessage LoginReset(
        string recipient,
        string nodeName,
        string nodeAddress,
        OneTimeCode code,
        TimeSpan lifetime)
    {
        return new MailMessage(recipient, $"Your new login for {nodeName}", $"""
            Hello,

            the operator of {nodeName} has reset the login of your account. Choose a new password and set up your
            authenticator app here:

            {nodeAddress}/reset/#code={code.Reveal()}

            The link is only for you. It works once, within the next {lifetime.TotalDays:0} days. Do not pass it on:
            whoever opens it can take over your account.

            Your old password does not work any more. If you did not ask for this, please contact the operator:

            {nodeAddress}/legal
            """);
    }

    /// <summary>Proves that the address belongs to the owner of the account.</summary>
    public static MailMessage ConfirmAddress(string recipient, string nodeName, OneTimeCode code)
    {
        return new MailMessage(recipient, $"Confirm your email address for {nodeName}", $"""
            Hello,

            someone wants to use this email address for an account on {nodeName}. If it was you, enter this code on the
            page of your account within 30 minutes:

            {code.Reveal()}

            If it was not you, you need not do anything. Your address is not stored then.
            """);
    }

    /// <summary>Lets a Node Admin check the mail settings.</summary>
    public static MailMessage Test(string recipient, string nodeName)
    {
        return new MailMessage(recipient, $"Test email from {nodeName}", $"""
            Hello,

            if you can read this, {nodeName} can send emails.
            """);
    }
}
