using System.Buffers.Binary;

namespace Tavrn.Node.Tests.Files;

/// <summary>The beginnings of files, which is all that the Node looks at.</summary>
internal static class Pictures
{
    /// <summary>Creates a PNG file of this size in pixels, filled up with zeros.</summary>
    /// <param name="width">In pixels.</param>
    /// <param name="height">In pixels.</param>
    /// <param name="length">How long the file is, in bytes.</param>
    /// <param name="last">Makes files of the same size different.</param>
    public static byte[] Png(int width = 128, int height = 128, int length = 100, byte last = 0)
    {
        byte[] file = new byte[length];
        Convert.FromHexString("89504E470D0A1A0A0000000D49484452").CopyTo(file, 0);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(20), height);
        file[^1] = last;
        return file;
    }

    public static byte[] Gif(int width, int height)
    {
        byte[] file = new byte[100];
        "GIF89a"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(6), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(8), (ushort)height);
        return file;
    }
}
