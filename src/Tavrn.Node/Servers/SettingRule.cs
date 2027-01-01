namespace Tavrn.Node.Servers;

/// <summary>What Node Admins allow for one setting of the Servers.</summary>
/// <param name="Default">Counts until a Server chooses something else.</param>
/// <param name="Lowest">The lowest value that a Server can choose.</param>
/// <param name="Highest">The highest value. Single Servers can have another one.</param>
internal sealed record SettingRule(long Default, long Lowest, long Highest);
