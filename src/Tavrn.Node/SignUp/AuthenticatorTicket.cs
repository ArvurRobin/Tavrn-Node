using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Tavrn.Hosting.Security;
using Tavrn.Node.Identity;

namespace Tavrn.Node.SignUp;

/// <summary>
/// Gives the browser an encrypted copy of a new authenticator secret, which it sends back with the last step. The
/// Node itself keeps nothing in between, so strangers cannot fill its memory with sign-ups they never finish.
/// </summary>
internal sealed class AuthenticatorTicket
{
    private const string Purpose = "authenticator of a sign-up";
    private const int TimeBytes = sizeof(long);

    // Enough to install an authenticator app first.
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(30);

    private readonly SecretBox _secrets;
    private readonly TimeProvider _time;

    public AuthenticatorTicket(NodeKeys keys, TimeProvider time)
    {
        _secrets = new SecretBox(keys.SecretsKey);
        _time = time;
    }

    /// <param name="authenticator">Stays with the caller, who wipes it.</param>
    public byte[] Write(AuthenticatorSecret authenticator)
    {
        // Stored as: end of its life, secret.
        byte[] content = new byte[TimeBytes + authenticator.Bytes.Length];
        using var wiped = new Secret(content);
        BinaryPrimitives.WriteInt64BigEndian(content, (_time.GetUtcNow() + s_lifetime).ToUnixTimeMilliseconds());
        authenticator.Bytes.CopyTo(content.AsSpan(TimeBytes));
        return _secrets.Seal(content, Purpose);
    }

    /// <returns>False if the ticket is too old or does not come from this Node.</returns>
    public bool TryRead(byte[] ticket, [NotNullWhen(true)] out AuthenticatorSecret? authenticator)
    {
        authenticator = null;
        if (!_secrets.TryOpen(ticket, Purpose, out Secret? content))
        {
            return false;
        }

        using (content)
        {
            long end = BinaryPrimitives.ReadInt64BigEndian(content.Bytes);
            if (end <= _time.GetUtcNow().ToUnixTimeMilliseconds())
            {
                return false;
            }

            authenticator = new AuthenticatorSecret(new Secret(content.Bytes[TimeBytes..].ToArray()));
            return true;
        }
    }
}
