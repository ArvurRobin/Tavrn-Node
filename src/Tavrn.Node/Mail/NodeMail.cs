using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using MimeKit;
using MimeKit.Utils;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Identity;
using Tavrn.Node.Storage;

namespace Tavrn.Node.Mail;

/// <summary>
/// Sends emails through the mail server that the Node Admin has entered. Each one is sent at once, while the person who
/// caused it waits, so they learn whether it worked and the Node has to store no unsent emails.
/// </summary>
internal sealed class NodeMail
{
    private const string PasswordPurpose = "password of the mail server";

    // Mail servers usually answer within a second. The person is waiting.
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(20);

    private readonly Database _database;
    private readonly SecretBox _secrets;
    private readonly TimeProvider _time;
    private readonly ILogger<NodeMail> _logger;
    private volatile MailSettings? _settings;

    public NodeMail(Database database, NodeKeys keys, TimeProvider time, ILogger<NodeMail> logger)
    {
        _database = database;
        _secrets = new SecretBox(keys.SecretsKey);
        _time = time;
        _logger = logger;
    }

    /// <summary>The current settings, or nothing if the Node sends no emails.</summary>
    public MailSettings? Settings => _settings;

    /// <summary>Must run before the first request arrives.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        _settings = await _database.ReadAsync(MailSettingsStore.Read, cancellationToken);
    }

    /// <summary>Stores new settings within a change. They apply after the next <see cref="LoadAsync"/>.</summary>
    /// <param name="connection">The connection of the change.</param>
    /// <param name="settings">Must be tidy, see <see cref="MailSettings.Tidy"/>.</param>
    /// <param name="password">Nothing keeps the stored one.</param>
    public void Write(SqliteConnection connection, MailSettings settings, string? password)
    {
        MailSettingsStore.Write(connection, settings);
        if (password is null)
        {
            return;
        }

        byte[] bytes = Encoding.UTF8.GetBytes(password);
        MailSettingsStore.WriteSealedPassword(connection, _secrets.Seal(bytes, PasswordPurpose));
        CryptographicOperations.ZeroMemory(bytes);
    }

    /// <summary>Deletes the settings. The Node sends no emails after that.</summary>
    public async Task RemoveAsync(
        CancellationToken cancellationToken,
        Action<SqliteConnection>? alongside = null)
    {
        await _database.WriteAsync(
            connection =>
            {
                alongside?.Invoke(connection);
                return MailSettingsStore.Remove(connection);
            },
            cancellationToken);
        _settings = null;
    }

    /// <summary>Sends an email.</summary>
    /// <param name="compose">Receives the display name of the Node and its address for links.</param>
    /// <param name="cancellationToken">Gives up waiting.</param>
    public async Task<MailResult> SendAsync(
        Func<string, string, MailMessage> compose,
        CancellationToken cancellationToken)
    {
        // Read once, so that a change in between cannot mix old and new settings.
        (MailSettings? settings, byte[] sealedPassword, string nodeName) = await _database.ReadAsync(
            connection => (
                MailSettingsStore.Read(connection),
                MailSettingsStore.ReadSealedPassword(connection),
                NodeSettingsTable.ReadDisplayName(connection)),
            cancellationToken);
        if (settings is null)
        {
            return MailResult.NotSetUp;
        }

        using MimeMessage message = Pack(compose(nodeName, settings.NodeAddress), settings, nodeName);
        MailResult result = await DeliverAsync(message, settings, sealedPassword, cancellationToken);
        if (result != MailResult.Sent)
        {
            NodeLog.MailFailed(_logger, result);
        }

        return result;
    }

    private static string FindDomain(MailSettings settings)
    {
        return settings.Sender[(settings.Sender.IndexOf('@', StringComparison.Ordinal) + 1)..];
    }

    private static SmtpClient CreateClient(MailSettings settings)
    {
        return new SmtpClient
        {
            // Mail servers write this into the email. The library would take the name or address of the machine.
            LocalDomain = FindDomain(settings),

            // The certificate itself is always checked. This would only ask its issuer whether it was withdrawn, and
            // no email could be sent whenever the issuer does not answer. .NET leaves it off as well.
            CheckCertificateRevocation = false,
        };
    }

    private static Task ConnectAsync(SmtpClient client, MailSettings settings, CancellationToken cancellationToken)
    {
        SecureSocketOptions encryption = settings.Encryption switch
        {
            MailEncryption.Tls => SecureSocketOptions.SslOnConnect,
            // Fails if the server does not offer it, instead of going on without encryption.
            MailEncryption.StartTls => SecureSocketOptions.StartTls,
            _ => SecureSocketOptions.None,
        };
        return client.ConnectAsync(settings.Host, settings.Port, encryption, cancellationToken);
    }

    /// <returns>False for errors that no mail server can cause. They are faults of the Node.</returns>
    private static bool TryExplain(Exception error, [NotNullWhen(true)] out MailResult? result)
    {
        result = error switch
        {
            // The library reports a missing STARTTLS this way.
            SslHandshakeException or NotSupportedException => MailResult.NotEncrypted,
            AuthenticationException => MailResult.LoginRefused,
            SmtpCommandException => MailResult.Refused,
            SocketException or IOException or SmtpProtocolException or OperationCanceledException =>
                MailResult.Unreachable,
            _ => null,
        };
        return result is not null;
    }

    private MimeMessage Pack(MailMessage content, MailSettings settings, string nodeName)
    {
        var message = new MimeMessage
        {
            Subject = content.Subject,
            Date = _time.GetUtcNow(),
            // Without this, the library would write the name of the machine into it.
            MessageId = MimeUtils.GenerateMessageId(FindDomain(settings)),
            Body = new TextPart("plain") { Text = content.Text },
        };
        message.From.Add(new MailboxAddress(nodeName, settings.Sender));
        message.To.Add(new MailboxAddress(name: null, content.Recipient));

        // Stops mail programs from answering with "I am on holiday".
        message.Headers.Add(HeaderId.AutoSubmitted, "auto-generated");
        return message;
    }

    private async Task<MailResult> DeliverAsync(
        MimeMessage message,
        MailSettings settings,
        byte[] sealedPassword,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_patience);
        MailResult? problem = null;
        try
        {
            using SmtpClient client = CreateClient(settings);
            await ConnectAsync(client, settings, timeout.Token);
            if (settings.Username != "" && !await TryLogInAsync(client, settings, sealedPassword, timeout.Token))
            {
                return MailResult.LoginRefused;
            }

            await client.SendAsync(new SendRequest(message), timeout.Token);
            return MailResult.Sent;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && TryExplain(error, out problem))
        {
            return problem.Value;
        }
    }

    private async Task<bool> TryLogInAsync(
        SmtpClient client,
        MailSettings settings,
        byte[] sealedPassword,
        CancellationToken cancellationToken)
    {
        if (!client.Capabilities.Contains("AUTH")
            || !_secrets.TryOpen(sealedPassword, PasswordPurpose, out Secret? password))
        {
            return false;
        }

        using (password)
        {
            await client.AuthenticateAsync(
                settings.Username,
                Encoding.UTF8.GetString(password.Bytes),
                cancellationToken);
            return true;
        }
    }
}
