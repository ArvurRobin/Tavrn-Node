namespace Tavrn.Node.Administration;

/// <summary>What counts for all Servers, see <see cref="Servers.SettingRule"/>.</summary>
/// <param name="Setting">The number of the setting, see ServerSetting in server.proto.</param>
/// <param name="Default">Counts until a Server chooses something else.</param>
/// <param name="Lowest">The lowest value that a Server can choose.</param>
/// <param name="Highest">The highest value that a Server can choose.</param>
internal sealed record AdministeredSetting(int Setting, long Default, long Lowest, long Highest);
