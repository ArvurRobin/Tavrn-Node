using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

namespace Tavrn.Node.Files;

/// <summary>
/// Finds the size of a JPEG picture. It lies behind a chain of other parts, such as a preview or the settings of the
/// camera, which are skipped.
/// </summary>
internal static class JpegSize
{
    // Real pictures have about ten.
    private const int MostParts = 200;

    private const int StartOfScan = 0xDA;
    private const int FirstFrame = 0xC0;
    private const int LastFrame = 0xCF;

    public static FileFacts Read(SafeFileHandle file)
    {
        // The mark of the part, its length, and what is needed of its content.
        Span<byte> part = stackalloc byte[9];
        long offset = 2;
        for (int i = 0; i < MostParts && ContentInspector.ReadAt(file, part, offset) == part.Length; i++)
        {
            int kind = part[1];
            if (part[0] != 0xFF || kind == StartOfScan)
            {
                break;
            }

            if (kind == 0xFF)
            {
                // Padding in front of a mark.
                offset++;
                continue;
            }

            if (IsFrame(kind))
            {
                return ContentInspector.Picture(
                    MediaType.Jpeg,
                    BinaryPrimitives.ReadUInt16BigEndian(part[7..]),
                    BinaryPrimitives.ReadUInt16BigEndian(part[5..]));
            }

            offset += 2 + BinaryPrimitives.ReadUInt16BigEndian(part[2..]);
        }

        return default;
    }

    /// <summary>Three numbers in between mean other things, such as tables.</summary>
    private static bool IsFrame(int kind)
    {
        return kind is >= FirstFrame and <= LastFrame and not (0xC4 or 0xC8 or 0xCC);
    }
}
