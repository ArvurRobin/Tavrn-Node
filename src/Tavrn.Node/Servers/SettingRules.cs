using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>The settings that Node Admins limit, and what counts until a Node Admin changes it.</summary>
internal static class SettingRules
{
    /// <summary>A limit that never takes effect. It is a number, so that comparing with it just works.</summary>
    public const long NoLimit = int.MaxValue;

    private const long LongestLogDays = 3650;

    // Longer ones would not fit into what an app can send at once, and a page of them would take long to load.
    private const long MostMessageCharacters = 10_000;

    /// <summary>All settings, in the order in which people see them.</summary>
    public static IReadOnlyList<ServerSetting> All { get; } =
        [.. Enum.GetValues<ServerSetting>().Where(setting => setting != ServerSetting.Unspecified)];

    /// <summary>Returns the rule that a new Node has.</summary>
    public static SettingRule GetInitial(ServerSetting setting)
    {
        return setting switch
        {
            ServerSetting.MessagesAtOnce => new SettingRule(100, 1, 100),
            ServerSetting.MessagesPerSecond => new SettingRule(20, 1, 20),
            ServerSetting.StorageMegabytes => new SettingRule(5120, 0, 5120),
            ServerSetting.FileMegabytes => new SettingRule(25, 0, 25),
            ServerSetting.PeopleInVoice => new SettingRule(NoLimit, 0, NoLimit),
            ServerSetting.LogDays => new SettingRule(365, 365, 365),
            ServerSetting.MessageCharacters => new SettingRule(4000, 1, MostMessageCharacters),
            ServerSetting.Pins => new SettingRule(50, 0, 250),
            _ => throw new ArgumentOutOfRangeException(nameof(setting)),
        };
    }

    public static bool IsKnown(ServerSetting setting)
    {
        return setting != ServerSetting.Unspecified && Enum.IsDefined(setting);
    }

    /// <summary>Tells whether a Node Admin can choose this rule.</summary>
    public static bool IsAllowed(ServerSetting setting, SettingRule rule)
    {
        return rule.Lowest >= GetInitialLowest(setting)
            && rule.Lowest <= rule.Default
            && rule.Default <= rule.Highest
            && rule.Highest <= GetMost(setting);
    }

    /// <summary>Tells whether a Node Admin can give a single Server this limit.</summary>
    public static bool IsAllowedLimit(ServerSetting setting, long highest)
    {
        return highest >= GetInitialLowest(setting) && highest <= GetMost(setting);
    }

    private static long GetInitialLowest(ServerSetting setting)
    {
        // Logs are personal data, so they can also be kept shorter than a year.
        return setting == ServerSetting.LogDays ? 1 : GetInitial(setting).Lowest;
    }

    private static long GetMost(ServerSetting setting)
    {
        return setting switch
        {
            ServerSetting.LogDays => LongestLogDays,
            ServerSetting.MessageCharacters => MostMessageCharacters,
            _ => NoLimit,
        };
    }
}
