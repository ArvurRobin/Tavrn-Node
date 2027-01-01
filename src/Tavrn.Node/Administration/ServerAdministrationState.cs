using Tavrn.Node.Servers;

namespace Tavrn.Node.Administration;

/// <summary>What Node Admins have decided about all Servers.</summary>
/// <param name="CreationMode">Who may create Servers.</param>
/// <param name="ServersPerAccount">How many one account can have. Node Admins can have any number.</param>
/// <param name="Creators">The accounts that were chosen one by one.</param>
/// <param name="Settings">The defaults and limits.</param>
internal sealed record ServerAdministrationState(
    ServerCreationMode CreationMode,
    int ServersPerAccount,
    IReadOnlyList<ServerCreator> Creators,
    IReadOnlyList<AdministeredSetting> Settings);
