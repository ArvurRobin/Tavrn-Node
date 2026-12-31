using System.Security.Cryptography;
using Tavrn.Hosting.Security;

namespace Tavrn.Node.Accounts;

/// <summary>An email address that its owner still has to confirm.</summary>
/// <param name="Address">Where the code was sent.</param>
/// <param name="CodeHash">The code itself is only in the email.</param>
internal sealed record PendingEmail(string Address, byte[] CodeHash)
{
    /// <summary>Tells whether this is the code from the email. It is too long to be found by trying.</summary>
    public bool IsConfirmedBy(string enteredCode)
    {
        return OneTimeCode.TryRead(enteredCode, out OneTimeCode? code)
            && CryptographicOperations.FixedTimeEquals(code.Hash(), CodeHash);
    }
}
