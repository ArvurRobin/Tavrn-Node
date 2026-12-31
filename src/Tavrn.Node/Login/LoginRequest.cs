namespace Tavrn.Node.Login;

/// <summary>Everything for a login at once, so the answer never tells which part was wrong.</summary>
/// <param name="Username">Upper and lower case count as the same.</param>
/// <param name="Password">In the Unicode form NFC.</param>
/// <param name="Code">From the authenticator app, or a backup code.</param>
/// <param name="DeviceName">Shown to the owner of the account in the list of sessions.</param>
/// <param name="IsBrowser">
/// True for a page in a browser: the key then goes into a cookie that scripts cannot read. An app gets it in the
/// answer, and sends it as "Authorization: Bearer" with each request.
/// </param>
/// <param name="RestoresAccount">
/// True brings the account back if it is deleted but still in the archive. Left out by apps that do not know it yet.
/// </param>
internal sealed record LoginRequest(
    string Username,
    string Password,
    string Code,
    string DeviceName,
    bool IsBrowser,
    bool RestoresAccount = false);
