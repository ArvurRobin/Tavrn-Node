using Tavrn.Node.Accounts;

namespace Tavrn.Node.Login;

/// <summary>The result of a try: no error, or the reason why it was refused.</summary>
/// <param name="Error">The reason.</param>
/// <param name="Wait">How long to wait before the next try. Zero unless there were too many.</param>
/// <param name="Reason">Why a Node Admin has suspended the account. Nothing for every other error.</param>
/// <param name="RestorableUntil">
/// How long a deleted account can be restored. Milliseconds since 1970, UTC. Nothing for every other error.
/// </param>
internal readonly record struct LoginProblem(
    LoginError Error,
    TimeSpan Wait = default,
    string? Reason = null,
    long? RestorableUntil = null)
{
    public static LoginProblem None => new(LoginError.None);

    public static LoginProblem From(Confirmation confirmation)
    {
        if (confirmation.IsConfirmed)
        {
            return None;
        }

        return confirmation.Wait > TimeSpan.Zero
            ? new LoginProblem(LoginError.TooManyTries, confirmation.Wait)
            : new LoginProblem(LoginError.WrongCode);
    }
}
