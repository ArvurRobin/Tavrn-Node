namespace Tavrn.Node.Administration;

/// <summary>A limit that only one Server has.</summary>
/// <param name="Setting">The number of the setting, see ServerSetting in server.proto.</param>
/// <param name="Highest">The highest value that this Server can choose.</param>
internal sealed record ServerLimit(int Setting, long Highest);
