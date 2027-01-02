namespace Tavrn.Node.Files;

/// <summary>The official names of the types, as browsers and apps know them.</summary>
internal static class MediaTypes
{
    public static string GetName(MediaType type)
    {
        return type switch
        {
            MediaType.Png => "image/png",
            MediaType.Jpeg => "image/jpeg",
            MediaType.Gif => "image/gif",
            MediaType.WebP => "image/webp",
            MediaType.Mp4 => "video/mp4",
            MediaType.WebM => "video/webm",
            MediaType.Mp3 => "audio/mpeg",
            MediaType.Ogg => "audio/ogg",
            MediaType.Wav => "audio/wav",
            MediaType.Flac => "audio/flac",
            MediaType.Mp4Audio => "audio/mp4",
            _ => "application/octet-stream",
        };
    }
}
