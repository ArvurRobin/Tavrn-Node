using Tavrn.Hosting.Security;

namespace Tavrn.Node.Accounts;

/// <summary>What became of a reset.</summary>
/// <param name="Error">Why it was refused, if it was.</param>
/// <param name="Wait">How long to wait before the next try, after too many wrong codes.</param>
/// <param name="Code">Lets the owner choose a new login. It cannot be shown again.</param>
/// <param name="Owner">Who has to get the code.</param>
internal sealed record ResetResult(
    AccountActionError Error,
    TimeSpan Wait = default,
    OneTimeCode? Code = null,
    AccountOwner? Owner = null);
