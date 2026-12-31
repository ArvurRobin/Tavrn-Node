namespace Tavrn.Node.Administration;

/// <summary>Answer to every refused request.</summary>
/// <param name="Error">The reason.</param>
/// <param name="WaitSeconds">How long to wait before the next try, or 0.</param>
internal sealed record AdministrationRefusal(AdministrationError Error, int WaitSeconds);
