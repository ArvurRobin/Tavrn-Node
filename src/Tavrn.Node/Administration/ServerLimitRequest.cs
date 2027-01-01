namespace Tavrn.Node.Administration;

/// <summary>Gives a single Server another limit.</summary>
/// <param name="ServerId">See <see cref="Protocol.ServerId"/>.</param>
/// <param name="Setting">The number of the setting, see ServerSetting in server.proto.</param>
/// <param name="Highest">The new limit. Nothing gives the Server the same as all others.</param>
/// <param name="Reason">The Admins of the Server see it in their log.</param>
internal sealed record ServerLimitRequest(string ServerId, int Setting, long? Highest, string Reason);
