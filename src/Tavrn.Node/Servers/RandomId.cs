using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Tavrn.Node.Servers;

/// <summary>Creates the IDs of channels, roles and other parts of a Server.</summary>
internal static class RandomId
{
    /// <summary>
    /// Returns a random number above 0 with 63 bits. Two are never the same in practice, also on different Servers, and
    /// nobody can guess the ID of a hidden channel.
    /// </summary>
    public static long Create()
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        long id;
        do
        {
            RandomNumberGenerator.Fill(bytes);
            id = BinaryPrimitives.ReadInt64LittleEndian(bytes) & long.MaxValue;
        }
        while (id == 0);
        return id;
    }
}
