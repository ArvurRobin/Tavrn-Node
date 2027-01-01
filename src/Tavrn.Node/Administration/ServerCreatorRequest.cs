namespace Tavrn.Node.Administration;

/// <summary>Lets an account create Servers, or takes that back.</summary>
internal sealed record ServerCreatorRequest(string Username, bool IsAllowed);
