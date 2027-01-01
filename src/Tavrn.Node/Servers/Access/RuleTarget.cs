namespace Tavrn.Node.Servers.Access;

/// <summary>Whom a rule of a channel is for.</summary>
/// <param name="Kind">What the ID names.</param>
/// <param name="Id">The ID of the role, the group or the account.</param>
internal readonly record struct RuleTarget(RuleTargetKind Kind, long Id);
