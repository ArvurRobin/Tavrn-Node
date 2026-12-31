using System.Diagnostics.CodeAnalysis;
using Tavrn.Hosting.Security;
using Tavrn.Node.Identity;

namespace Tavrn.Node.Accounts;

/// <summary>
/// Gives the browser an encrypted copy of a new authenticator secret, which it sends back with the last step.
/// </summary>
internal sealed class AuthenticatorTicket
{
    private const string Purpose = "new authenticator";

    private readonly TimedBox _box;

    public AuthenticatorTicket(NodeKeys keys, TimeProvider time)
    {
        _box = new TimedBox(keys, time);
    }

    /// <param name="authenticator">Stays with the caller, who wipes it.</param>
    public byte[] Write(AuthenticatorSecret authenticator)
    {
        return _box.Seal(authenticator.Bytes, Purpose);
    }

    /// <returns>False if the ticket is too old or does not come from this Node.</returns>
    public bool TryRead(byte[] ticket, [NotNullWhen(true)] out AuthenticatorSecret? authenticator)
    {
        bool isValid = _box.TryOpen(ticket, Purpose, out Secret? secret);
        authenticator = isValid ? new AuthenticatorSecret(secret!) : null;
        return isValid;
    }
}
