using System.Security.Cryptography;

namespace Tavrn.Node.Identity;

/// <summary>
/// Names this Node for as long as it exists, also after it moves to another machine or renews its key. Nobody has
/// to hand it out, because it is the hash of the Node's first public key.
/// </summary>
/// <param name="Text">64 characters: SHA-256 in hexadecimal, in small letters.</param>
internal readonly record struct NodeId(string Text)
{
    /// <param name="firstPublicKey">The public half of the Node's very first key.</param>
    public static NodeId From(ReadOnlyMemory<byte> firstPublicKey)
    {
        return new NodeId(Convert.ToHexStringLower(SHA256.HashData(firstPublicKey.Span)));
    }

    public override string ToString()
    {
        return Text;
    }
}
