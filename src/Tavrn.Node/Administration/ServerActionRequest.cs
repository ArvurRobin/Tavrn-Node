namespace Tavrn.Node.Administration;

/// <summary>Asks for something that a Node Admin does with a Server.</summary>
/// <param name="ServerId">See <see cref="Protocol.ServerId"/>.</param>
/// <param name="Reason">The Admins of the Server see it.</param>
internal sealed record ServerActionRequest(string ServerId, string Reason);
