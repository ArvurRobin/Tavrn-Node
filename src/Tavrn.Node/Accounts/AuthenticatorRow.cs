namespace Tavrn.Node.Accounts;

/// <summary>What is stored about the authenticator app of an account.</summary>
/// <param name="SealedSecret">Opened by <see cref="AuthenticatorSafe"/>.</param>
/// <param name="LastUsedStep">Only codes after this one are accepted.</param>
internal sealed record AuthenticatorRow(byte[] SealedSecret, long LastUsedStep);
