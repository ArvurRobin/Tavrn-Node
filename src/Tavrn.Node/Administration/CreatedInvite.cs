namespace Tavrn.Node.Administration;

/// <summary>A new invitation.</summary>
/// <param name="Code">Belongs into the link to the sign-up page. The Node does not show it again.</param>
internal sealed record CreatedInvite(string Code);
