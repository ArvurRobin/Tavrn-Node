namespace Tavrn.Node.Administration;

/// <summary>Answer to every refused request.</summary>
internal sealed record AdministrationRefusal(AdministrationError Error);
