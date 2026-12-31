namespace Tavrn.Node.Accounts;

/// <summary>To whom an account belongs.</summary>
/// <param name="Id">The account.</param>
/// <param name="Username">Its current name.</param>
/// <param name="Email">Confirmed by the owner. Nothing if there is none.</param>
internal sealed record AccountOwner(AccountId Id, string Username, string? Email);
