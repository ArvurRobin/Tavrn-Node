namespace Tavrn.Node.Files;

/// <summary>What the Node has found out about the content of a file.</summary>
/// <param name="Type">What it is.</param>
/// <param name="Width">In pixels, and 0 if it is no picture.</param>
/// <param name="Height">In pixels, and 0 if it is no picture.</param>
internal readonly record struct FileFacts(MediaType Type, int Width = 0, int Height = 0)
{
    public bool IsPicture => Width > 0 && Height > 0;
}
