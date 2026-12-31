namespace Tavrn.Node.Accounts;

/// <summary>One of the devices on which someone is logged in, as its owner sees it.</summary>
/// <param name="Id">Names the session when it is ended.</param>
/// <param name="DeviceName">What the device calls itself, for example "Firefox on Linux".</param>
/// <param name="CreatedAt">When the person logged in. Milliseconds since 1970, UTC.</param>
/// <param name="LastUsedAt">The same, only exact to the day.</param>
internal sealed record SessionInfo(long Id, string DeviceName, long CreatedAt, long LastUsedAt);
