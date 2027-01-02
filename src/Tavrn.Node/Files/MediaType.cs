namespace Tavrn.Node.Files;

/// <summary>What the Node recognises in files. The numbers are stored in the database, so they never change.</summary>
internal enum MediaType
{
    /// <summary>Everything else. Browsers only offer it as a download.</summary>
    Unknown = 0,

    Png = 1,
    Jpeg = 2,
    Gif = 3,
    WebP = 4,

    Mp4 = 10,
    WebM = 11,

    Mp3 = 20,
    Ogg = 21,
    Wav = 22,
    Flac = 23,
    Mp4Audio = 24,
}
