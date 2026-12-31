using Tavrn.Client;

namespace Tavrn.TestClient;

/// <summary>What was asked for on the command line.</summary>
/// <param name="Address">Which Node.</param>
/// <param name="ProfilePath">Where to remember the login.</param>
internal sealed record StartOptions(NodeAddress Address, string ProfilePath)
{
    public const string Usage = """
        Usage: Tavrn.TestClient <address> [profile file]

          address        The Node, for example localhost:8080
          profile file   Remembers the key of the Node and the login. Without it, "test-client.json" is used.
                         Whoever has this file is logged in. Use a second file to log in as someone else.
        """;

    private const string DefaultProfilePath = "test-client.json";

    /// <summary>Returns nothing if the arguments make no sense.</summary>
    public static StartOptions? Parse(string[] arguments)
    {
        if (arguments.Length is < 1 or > 2 || !NodeAddress.TryParse(arguments[0], out NodeAddress? address))
        {
            return null;
        }

        return new StartOptions(address, arguments.Length == 2 ? arguments[1] : DefaultProfilePath);
    }
}
