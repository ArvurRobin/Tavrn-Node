namespace Tavrn.Node.Files;

/// <summary>Why the Node does not take or hand out a file.</summary>
/// <param name="ErrorCode">The number of the reason in error_code.proto.</param>
internal sealed record FileRefusal(int ErrorCode);
