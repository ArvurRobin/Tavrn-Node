namespace Tavrn.Node.Chat;

/// <summary>Who is mentioned. The numbers are stored in the database, so they never change.</summary>
internal enum MentionKind
{
    Account = 1,
    Role = 2,
    Group = 3,
    Everyone = 4,
}
