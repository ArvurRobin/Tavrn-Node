namespace Tavrn.Node.Administration;

/// <summary>Changes how many connections one IP address can hold at once.</summary>
internal sealed record ConnectionLimitRequest(int ConnectionsPerAddress);
