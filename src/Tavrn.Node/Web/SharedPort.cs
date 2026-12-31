using System.IO.Pipelines;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Core;

namespace Tavrn.Node.Web;

/// <summary>
/// Accepts encrypted and plain connections on the same port. Apps always encrypt, and the Node proves itself to them
/// with its own key. Browsers trust only certificates of known authorities, so until the Node can get one, people use
/// its pages without encryption, and only from nearby, see <see cref="PlainHttpRule"/>.
/// </summary>
internal static class SharedPort
{
    // The first byte of every TLS connection. No HTTP request begins with it.
    private const byte TlsHandshake = 0x16;

    private static readonly TimeSpan s_timeForFirstByte = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan s_timeForHandshake = TimeSpan.FromSeconds(10);

    /// <param name="listener">The port. Whatever is added to it later sees only decrypted data.</param>
    /// <param name="certificate">Contains the key of the Node.</param>
    public static void UseEncryptionIfAsked(this ListenOptions listener, X509Certificate2 certificate)
    {
        ConnectionDelegate? afterEncryption = null;

        listener.Use(next => connection => RunAsync(connection, next, afterEncryption!));
        listener.UseHttps(certificate, https =>
        {
            https.SslProtocols = SslProtocols.Tls13;
            https.HandshakeTimeout = s_timeForHandshake;
        });

        // Does nothing with a connection. It only remembers what follows the encryption, so plain connections can go
        // there directly.
        listener.Use(next => afterEncryption = next);
    }

    private static async Task RunAsync(
        ConnectionContext connection,
        ConnectionDelegate encrypted,
        ConnectionDelegate plain)
    {
        if (await IsTlsAsync(connection) is bool isTls)
        {
            await (isTls ? encrypted(connection) : plain(connection));
        }
    }

    /// <summary>Looks at the first byte and leaves it in place.</summary>
    /// <returns>Nothing if the visitor sent none.</returns>
    private static async Task<bool?> IsTlsAsync(ConnectionContext connection)
    {
        PipeReader input = connection.Transport.Input;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(connection.ConnectionClosed);
        timeout.CancelAfter(s_timeForFirstByte);
        try
        {
            ReadResult result = await input.ReadAsync(timeout.Token);
            if (result.Buffer.IsEmpty)
            {
                return null;
            }

            bool isTls = result.Buffer.FirstSpan[0] == TlsHandshake;
            input.AdvanceTo(result.Buffer.Start);
            return isTls;
        }
        catch (Exception error) when (error is OperationCanceledException or IOException)
        {
            // Visitors who say nothing or leave at once are normal on the internet.
            return null;
        }
    }
}
