using System.Diagnostics.CodeAnalysis;
using Tavrn.Hosting.Security;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>Encrypts the authenticator secrets of the accounts before they reach the database.</summary>
internal sealed class AuthenticatorSafe
{
    private readonly SecretBox _secrets;

    public AuthenticatorSafe(NodeKeys keys)
    {
        _secrets = new SecretBox(keys.SecretsKey);
    }

    public byte[] Seal(AuthenticatorSecret authenticator, AccountId id)
    {
        return _secrets.Seal(authenticator.Bytes, NamePurpose(id));
    }

    /// <returns>False if it belongs to another account, or if someone changed the stored bytes.</returns>
    public bool TryOpen(
        byte[] sealedSecret,
        AccountId id,
        [NotNullWhen(true)] out AuthenticatorSecret? authenticator)
    {
        bool isOpen = _secrets.TryOpen(sealedSecret, NamePurpose(id), out Secret? secret);
        authenticator = isOpen ? new AuthenticatorSecret(secret!) : null;
        return isOpen;
    }

    private static string NamePurpose(AccountId id)
    {
        return $"authenticator of account {id}";
    }
}
