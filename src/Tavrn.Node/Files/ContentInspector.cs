using System.Buffers.Binary;
using Microsoft.Win32.SafeHandles;

namespace Tavrn.Node.Files;

/// <summary>
/// Recognises files by their content, because names and what apps claim can be wrong. It reads only the few bytes that
/// say what a file is and never decodes a picture, so a prepared file cannot attack the Node that way.
/// </summary>
internal static class ContentInspector
{
    // Long enough for the size of all pictures except for JPEG.
    private const int BeginningBytes = 64;

    public static FileFacts Inspect(SafeFileHandle file)
    {
        Span<byte> buffer = stackalloc byte[BeginningBytes];
        ReadOnlySpan<byte> start = buffer[..ReadAt(file, buffer, offset: 0)];
        if (start.StartsWith(PngMark))
        {
            return InspectPng(start);
        }

        if (start.StartsWith("GIF87a"u8) || start.StartsWith("GIF89a"u8))
        {
            return start.Length >= 10
                ? Picture(
                    MediaType.Gif,
                    BinaryPrimitives.ReadUInt16LittleEndian(start[6..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(start[8..]))
                : default;
        }

        if (start.StartsWith(JpegMark))
        {
            return JpegSize.Read(file);
        }

        return start.StartsWith("RIFF"u8) && start.Length >= 12 ? InspectRiff(start) : InspectSoundOrVideo(start);
    }

    /// <summary>Reads as much as there is, up to the length of the buffer.</summary>
    internal static int ReadAt(SafeFileHandle file, Span<byte> buffer, long offset)
    {
        int length = 0;
        while (length < buffer.Length)
        {
            int read = RandomAccess.Read(file, buffer[length..], offset + length);
            if (read == 0)
            {
                break;
            }

            length += read;
        }

        return length;
    }

    /// <summary>A picture without a size is damaged, and nobody could show it.</summary>
    internal static FileFacts Picture(MediaType type, long width, long height)
    {
        return width is > 0 and <= int.MaxValue && height is > 0 and <= int.MaxValue
            ? new FileFacts(type, (int)width, (int)height)
            : default;
    }

    private static ReadOnlySpan<byte> PngMark => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JpegMark => [0xFF, 0xD8, 0xFF];

    private static ReadOnlySpan<byte> WebMMark => [0x1A, 0x45, 0xDF, 0xA3];

    private static FileFacts InspectPng(ReadOnlySpan<byte> start)
    {
        return start.Length >= 24 && start[12..].StartsWith("IHDR"u8)
            ? Picture(
                MediaType.Png,
                BinaryPrimitives.ReadUInt32BigEndian(start[16..]),
                BinaryPrimitives.ReadUInt32BigEndian(start[20..]))
            : default;
    }

    private static FileFacts InspectRiff(ReadOnlySpan<byte> start)
    {
        ReadOnlySpan<byte> kind = start[8..];
        if (kind.StartsWith("WAVE"u8))
        {
            return new FileFacts(MediaType.Wav);
        }

        return kind.StartsWith("WEBP"u8) && start.Length >= 30 ? InspectWebP(start[12..]) : default;
    }

    /// <summary>WebP has three forms, each with another place for the size.</summary>
    private static FileFacts InspectWebP(ReadOnlySpan<byte> chunk)
    {
        const int SizeMask = 0x3FFF;
        ReadOnlySpan<byte> content = chunk[8..];
        if (chunk.StartsWith("VP8X"u8))
        {
            int width = content[4] | (content[5] << 8) | (content[6] << 16);
            int height = content[7] | (content[8] << 8) | (content[9] << 16);
            return Picture(MediaType.WebP, width + 1, height + 1);
        }

        if (chunk.StartsWith("VP8L"u8) && content[0] == 0x2F)
        {
            uint bits = BinaryPrimitives.ReadUInt32LittleEndian(content[1..]);
            return Picture(MediaType.WebP, (bits & SizeMask) + 1, ((bits >> 14) & SizeMask) + 1);
        }

        return chunk.StartsWith("VP8 "u8)
            ? Picture(
                MediaType.WebP,
                BinaryPrimitives.ReadUInt16LittleEndian(content[6..]) & SizeMask,
                BinaryPrimitives.ReadUInt16LittleEndian(content[8..]) & SizeMask)
            : default;
    }

    private static FileFacts InspectSoundOrVideo(ReadOnlySpan<byte> start)
    {
        if (start.Length >= 12 && start[4..].StartsWith("ftyp"u8))
        {
            return new FileFacts(ReadMp4Kind(start[8..]));
        }

        // The same mark also stands for Matroska, which browsers do not play. The name of the format follows closely.
        if (start.StartsWith(WebMMark))
        {
            return new FileFacts(start.IndexOf("webm"u8) > 0 ? MediaType.WebM : MediaType.Unknown);
        }

        if (start.StartsWith("OggS"u8))
        {
            return new FileFacts(MediaType.Ogg);
        }

        if (start.StartsWith("fLaC"u8))
        {
            return new FileFacts(MediaType.Flac);
        }

        // Without tags, MP3 begins with the mark of its first piece: 11 set bits, then the version and "layer 3".
        bool isMp3 = start.StartsWith("ID3"u8)
            || (start.Length >= 2 && start[0] == 0xFF && (start[1] & 0xE6) == 0xE2);
        return new FileFacts(isMp3 ? MediaType.Mp3 : MediaType.Unknown);
    }

    private static MediaType ReadMp4Kind(ReadOnlySpan<byte> brand)
    {
        if (brand.StartsWith("M4A "u8))
        {
            return MediaType.Mp4Audio;
        }

        // Pictures of phones and old QuickTime videos use the same form. Browsers cannot show them.
        bool isVideo = brand.StartsWith("iso"u8)
            || brand.StartsWith("mp4"u8)
            || brand.StartsWith("avc1"u8)
            || brand.StartsWith("M4V"u8);
        return isVideo ? MediaType.Mp4 : MediaType.Unknown;
    }
}
