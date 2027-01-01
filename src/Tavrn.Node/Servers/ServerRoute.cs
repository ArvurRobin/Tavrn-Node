using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Servers;

/// <summary>How one kind of request is answered.</summary>
internal sealed record ServerRoute(Func<ServerContext, Request, Reply> Answer, bool IsChange)
{
    public bool WorksSuspended { get; private init; }

    public bool WorksDeleted { get; private init; }

    public bool AnswersRepeats { get; private init; }

    public bool IsRepeatable { get; private init; }

    public static ServerRoute Read(Func<ServerContext, Request, Reply> answer, bool worksSuspended = false)
    {
        return new ServerRoute(answer, IsChange: false) { WorksSuspended = worksSuspended };
    }

    /// <summary>A change that does no harm when it is made again, so nobody has to remember it.</summary>
    public static ServerRoute Repeatable(Func<ServerContext, Request, Reply> answer)
    {
        return new ServerRoute(answer, IsChange: true) { IsRepeatable = true };
    }

    /// <param name="answer">Makes the change.</param>
    /// <param name="worksSuspended">Whether it is possible while the Server is suspended.</param>
    /// <param name="worksDeleted">Whether the Owner can do it while the Server is in the archive.</param>
    /// <param name="answersRepeats">Whether it also handles requests that come again itself.</param>
    public static ServerRoute Change(
        Func<ServerContext, Request, Reply> answer,
        bool worksSuspended = false,
        bool worksDeleted = false,
        bool answersRepeats = false)
    {
        return new ServerRoute(answer, IsChange: true)
        {
            WorksSuspended = worksSuspended,
            WorksDeleted = worksDeleted,
            AnswersRepeats = answersRepeats,
        };
    }
}
