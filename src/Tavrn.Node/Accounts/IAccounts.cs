namespace Tavrn.Node.Accounts;

/// <summary>What other parts of the Node may do with accounts.</summary>
internal interface IAccounts
{
    /// <summary>Tells whether the Node has at least one Node Admin. If not, it still has to be set up.</summary>
    Task<bool> HasNodeAdminAsync(CancellationToken cancellationToken);

    /// <summary>Creates the very first Node Admin.</summary>
    /// <returns>False if there already is one. Nothing is changed then.</returns>
    Task<bool> TryCreateFirstNodeAdminAsync(NewAccount account, CancellationToken cancellationToken);
}
