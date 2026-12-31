using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Tavrn.Hosting.Security;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Gives the browser an encrypted note of the email address to which the Node has just sent a code. The address is
/// only stored once the owner of the account sends the note back together with that code.
/// </summary>
internal sealed class EmailTicket
{
    private readonly TimedBox _box;

    public EmailTicket(NodeKeys keys, TimeProvider time)
    {
        _box = new TimedBox(keys, time);
    }

    public byte[] Write(AccountId account, string email, OneTimeCode code)
    {
        // Stored as: hash of the code, address.
        return _box.Seal([.. code.Hash(), .. Encoding.UTF8.GetBytes(email)], NamePurpose(account));
    }

    /// <returns>False if the ticket is too old, or belongs to another account.</returns>
    public bool TryRead(byte[] ticket, AccountId account, [NotNullWhen(true)] out PendingEmail? email)
    {
        email = null;
        if (!_box.TryOpen(ticket, NamePurpose(account), out Secret? content))
        {
            return false;
        }

        using (content)
        {
            email = new PendingEmail(
                Encoding.UTF8.GetString(content.Bytes[SHA256.HashSizeInBytes..]),
                content.Bytes[..SHA256.HashSizeInBytes].ToArray());
            return true;
        }
    }

    private static string NamePurpose(AccountId account)
    {
        return $"new email address of account {account}";
    }
}
