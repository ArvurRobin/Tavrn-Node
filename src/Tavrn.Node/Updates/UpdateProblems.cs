using Tavrn.Hosting.Updates;

namespace Tavrn.Node.Updates;

/// <summary>Translates the reasons of the shared code.</summary>
internal static class UpdateProblems
{
    public static UpdateProblem From(ReleaseProblem problem)
    {
        return problem switch
        {
            ReleaseProblem.None => UpdateProblem.None,
            ReleaseProblem.Unreachable => UpdateProblem.Unreachable,
            ReleaseProblem.WrongSignature => UpdateProblem.WrongSignature,
            ReleaseProblem.DamagedDownload => UpdateProblem.DamagedDownload,
            _ => UpdateProblem.NotSuitable,
        };
    }
}
