using System.Globalization;
using Tavrn.Hosting.Security;
using Tavrn.Node.Accounts;
using Tavrn.Node.Backups;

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

    /// <summary>Tells a Node Admin that the nightly backup does not work.</summary>
    /// <param name="nodeAdmin">Must have an email address.</param>
    /// <param name="nodeName">The display name of the Node.</param>
    /// <param name="nodeAddress">See <see cref="MailSettings.NodeAddress"/>.</param>
    /// <param name="problem">What is wrong.</param>
    public static MailMessage BackupFailed(
        AccountOwner nodeAdmin,
        string nodeName,
        string nodeAddress,
        BackupProblem problem)
    {
        string reason = problem switch
        {
            BackupProblem.DiskFull => "There is not enough free space.",
            BackupProblem.DatabaseDamaged =>
                "The database itself is damaged. Keep the older backups, and restore the newest one that works.",
            BackupProblem.BackupDamaged => "The file could not be read back correctly. The disk may be broken.",
            _ => "The folder for backups cannot be used. Is its disk connected, and may the Node write there?",
        };
        return new MailMessage(nodeAdmin.Email!, $"{nodeName} could not make a backup", $"""
            Hello {nodeAdmin.Username},

            {nodeName} could not make its nightly backup. {reason}

            The Node tries it again every hour. You see here whether it works:

            {nodeAddress}/admin/

            You only get this email once, until a backup has worked again.
            """);
    }

    /// <summary>Tells a Node Admin that there is a new version.</summary>
    /// <param name="nodeAdmin">Must have an email address.</param>
    /// <param name="nodeName">The display name of the Node.</param>
    /// <param name="nodeAddress">See <see cref="MailSettings.NodeAddress"/>.</param>
    /// <param name="version">The new version.</param>
    public static MailMessage UpdateAvailable(
        AccountOwner nodeAdmin,
        string nodeName,
        string nodeAddress,
        string version)
    {
        return new MailMessage(nodeAdmin.Email!, $"Version {version} is ready for {nodeName}", $"""
            Hello {nodeAdmin.Username},

            there is a new version of the Tavrn Node. You can install version {version} here:

            {nodeAddress}/admin/

            The Node makes a backup before, and returns to the old version if the new one does not work. Nobody can use
            it for about a minute meanwhile.
            """);
    }

    /// <inheritdoc cref="UpdateAvailable" />
    public static MailMessage UpdateUndone(
        AccountOwner nodeAdmin,
        string nodeName,
        string nodeAddress,
        string version)
    {
        return new MailMessage(nodeAdmin.Email!, $"The update of {nodeName} was undone", $"""
            Hello {nodeAdmin.Username},

            {nodeName} has tried version {version}, but it did not work on this machine. The old version runs again, and
            nothing was lost. The technical log in the data folder of the Node may say why.

            The Node does not try this version again by itself. You can do that here:

            {nodeAddress}/admin/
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

    /// <summary>
    /// Confirms a report of the public form. It repeats nothing of the report, because anyone can enter any address
    /// there.
    /// </summary>
    public static MailMessage ReportReceived(string recipient, string nodeName, string nodeAddress)
    {
        return new MailMessage(recipient, $"Your report to {nodeName}", $"""
            Hello,

            {nodeName} has received a report with this email address. The operator will check it and tell you the
            decision by email. After that, the Node deletes your report and your address.

            If you did not report anything, please tell the operator:

            {nodeAddress}/legal
            """);
    }

    /// <summary>Tells someone without an account what became of the report.</summary>
    public static MailMessage ReportDecided(
        string recipient,
        string nodeName,
        string nodeAddress,
        bool isUpheld,
        string answer)
    {
        string decision = isUpheld
            ? "and has acted on it"
            : "and has found no reason to act";
        return new MailMessage(recipient, $"Decision about your report to {nodeName}", $"""
            Hello,

            the operator of {nodeName} has checked your report {decision}. The reason:

            {answer}

            People have made this decision, not a program. If you disagree, you can write to the operator. You can also
            go to an out-of-court dispute settlement body or to a court. Your report and your address are now deleted
            from the Node. This is how you reach the operator:

            {nodeAddress}/legal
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
