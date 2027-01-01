using Tavrn.Hosting.Updates;

namespace Tavrn.Node.Updates;

/// <summary>Where the Node looks for new versions, and whom it trusts.</summary>
/// <param name="Address">Nothing if it should never ask.</param>
/// <param name="Trust">Whose versions it accepts.</param>
/// <param name="OwnVersion">Only newer ones are installed.</param>
/// <param name="HasStarter">Whether someone is there to start the new version.</param>
internal sealed record UpdateOptions(Uri? Address, ReleaseTrust Trust, Version OwnVersion, bool HasStarter)
{
    public bool IsPossible => Address is not null && Trust.HasKeys && HasStarter;
}
