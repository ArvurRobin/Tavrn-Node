namespace Tavrn.Node.Servers;

/// <summary>
/// Names a Server inside the Node. Apps never see it, they know the <see cref="Protocol.ServerId"/>. Everything that
/// reads or changes something of a Server takes this as a parameter, so that no query can forget which Server it is
/// for.
/// </summary>
/// <param name="Value">The key of the Server in the database. Short, because every row of the Server contains
/// it.</param>
internal readonly record struct ServerNumber(long Value);
