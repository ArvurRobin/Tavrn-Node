using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using Tavrn.Hosting.Security;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Encrypts something that a browser keeps between two steps and then sends back. The Node itself keeps nothing in
/// between, so nobody can fill its memory with changes they never finish.
/// </summary>
internal sealed class TimedBox
{
    private const int TimeBytes = sizeof(long);

    // Enough to install an authenticator app or to look for an email first.
    private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(30);

    private readonly SecretBox _secrets;
    private readonly TimeProvider _time;

    public TimedBox(NodeKeys keys, TimeProvider time)
    {
        _secrets = new SecretBox(keys.SecretsKey);
        _time = time;
    }

    /// <param name="content">Stays with the caller.</param>
    /// <param name="purpose">Only the same words open it again.</param>
    public byte[] Seal(ReadOnlySpan<byte> content, string purpose)
    {
        // Stored as: end of its life, content.
        byte[] bytes = new byte[TimeBytes + content.Length];
        using var wiped = new Secret(bytes);
        BinaryPrimitives.WriteInt64BigEndian(bytes, (_time.GetUtcNow() + s_lifetime).ToUnixTimeMilliseconds());
        content.CopyTo(bytes.AsSpan(TimeBytes));
        return _secrets.Seal(bytes, purpose);
    }

    /// <returns>False if it is too old, does not come from this Node or has another purpose.</returns>
    public bool TryOpen(byte[] sealedContent, string purpose, [NotNullWhen(true)] out Secret? content)
    {
        content = null;
        if (!_secrets.TryOpen(sealedContent, purpose, out Secret? opened))
        {
            return false;
        }

        using (opened)
        {
            long end = BinaryPrimitives.ReadInt64BigEndian(opened.Bytes);
            if (end <= _time.GetUtcNow().ToUnixTimeMilliseconds())
            {
                return false;
            }

            content = new Secret(opened.Bytes[TimeBytes..].ToArray());
            return true;
        }
    }
}
