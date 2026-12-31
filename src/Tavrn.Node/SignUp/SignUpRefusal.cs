namespace Tavrn.Node.SignUp;

/// <summary>Answer to every refused request.</summary>
internal sealed record SignUpRefusal(SignUpError Error);
