using Tavrn.Node.Servers;

namespace Tavrn.Node.Administration;

/// <summary>Decides who may create Servers.</summary>
internal sealed record ServerCreationRequest(ServerCreationMode Mode, int ServersPerAccount);
