namespace Tavrn.Node.Administration;

/// <summary>Gives a Server another Owner, for example because the old one never comes back.</summary>
/// <param name="ServerId">See <see cref="Protocol.ServerId"/>.</param>
/// <param name="Username">A member of the Server.</param>
/// <param name="Reason">The Admins of the Server see it.</param>
internal sealed record NameOwnerRequest(string ServerId, string Username, string Reason);
