namespace Tavrn.Node.Identity;

/// <summary>The outcome of opening the Node's keys.</summary>
/// <param name="Keys">The keys, or nothing if they cannot be used.</param>
/// <param name="Problem">What is wrong and what to do, for the person who starts the Node.</param>
internal sealed record NodeKeysResult(NodeKeys? Keys, string? Problem)
{
    public static NodeKeysResult Failed(string problem)
    {
        return new NodeKeysResult(null, problem);
    }
}
