namespace Tavrn.Node.Servers.Access;

/// <summary>The numbers are stored in the database, so they never change.</summary>
internal enum RuleTargetKind
{
    Role = 1,
    Group = 2,
    Account = 3,
}
