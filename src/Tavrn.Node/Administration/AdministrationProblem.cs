using Tavrn.Node.Accounts;

namespace Tavrn.Node.Administration;

/// <summary>The result of a request of a Node Admin: no error, or the reason why it was refused.</summary>
/// <param name="Error">The reason.</param>
/// <param name="Wait">How long to wait before the next try, after too many wrong codes. Otherwise zero.</param>
internal readonly record struct AdministrationProblem(AdministrationError Error, TimeSpan Wait = default)
{
    public static AdministrationProblem From(AccountActionError error, TimeSpan wait = default)
    {
        AdministrationError reason = error switch
        {
            AccountActionError.None => AdministrationError.None,
            AccountActionError.NotAllowed => AdministrationError.NotAllowed,
            AccountActionError.InvalidUsername => AdministrationError.InvalidUsername,
            AccountActionError.UsernameTaken => AdministrationError.UsernameTaken,
            AccountActionError.InvalidEmail => AdministrationError.InvalidEmail,
            AccountActionError.NotAMember => AdministrationError.NotAMember,
            AccountActionError.InvalidReason => AdministrationError.InvalidReason,
            AccountActionError.OwnAccount => AdministrationError.OwnAccount,
            AccountActionError.WrongCode => AdministrationError.WrongCode,
            AccountActionError.TooManyTries => AdministrationError.TooManyTries,
            _ => AdministrationError.NotFound,
        };
        return new AdministrationProblem(reason, wait);
    }

    public static AdministrationProblem From(Confirmation confirmation)
    {
        if (confirmation.IsConfirmed)
        {
            return new AdministrationProblem(AdministrationError.None);
        }

        return confirmation.Wait > TimeSpan.Zero
            ? new AdministrationProblem(AdministrationError.TooManyTries, confirmation.Wait)
            : new AdministrationProblem(AdministrationError.WrongCode);
    }
}
