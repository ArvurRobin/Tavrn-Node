using System.Globalization;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;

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

    /// <summary>
    /// Tells the owner of an address why there is no code. Only they may know that there is an account.
    /// </summary>
    public static MailMessage AddressTaken(string recipient, string nodeName)
    {
        return new MailMessage(recipient, $"Your email address is already in use on {nodeName}", $"""
            Hello,

            someone wants to use this email address for an account on {nodeName}. Another account there already has it,
            and each address can belong to only one account.

            If it was you, log in to the other account and delete the address there first, or use another address.
            If it was not you, you need not do anything. Nothing has changed.
            """);
    }

    /// <summary>Tells someone in time that an account nobody uses will be deleted.</summary>
    /// <param name="owner">Must have an email address.</param>
    /// <param name="nodeName">The display name of the Node.</param>
    /// <param name="nodeAddress">See <see cref="MailSettings.NodeAddress"/>.</param>
    /// <param name="deletedAt">The earliest day.</param>
    public static MailMessage UnusedAccount(
        AccountOwner owner,
        string nodeName,
        string nodeAddress,
        DateTimeOffset deletedAt)
    {
        string firstDay = deletedAt.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        double archiveDays = AccountArchive.Lifetime.TotalDays;
        return new MailMessage(owner.Email!, $"Your account on {nodeName} will be deleted", $"""
            Hello {owner.Username},

            nobody has used your account on {nodeName} for a long time. The Node will therefore delete it on
            {firstDay} or a little later. Do you want to keep it? Then log in once before that day:

            {nodeAddress}/login/

            Otherwise you need not do anything. For {archiveDays:0} days after the deletion, you can still restore the
            account by logging in. After that, your data is removed. Your messages stay, but without your name.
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
