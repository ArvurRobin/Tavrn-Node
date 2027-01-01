namespace Tavrn.Node.Accounts;

/// <summary>What became of an attempt to delete an account.</summary>
internal enum ArchiveResult
{
    Archived,

    /// <summary>Nobody could run the Node any more without this account.</summary>
    LastNodeAdmin,

    /// <summary>The account owns a Server, which would have no Owner then.</summary>
    OwnsServer,
}
