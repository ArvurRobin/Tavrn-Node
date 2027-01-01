using Microsoft.Extensions.Logging;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Servers;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Gateway;

/// <summary>
/// Answers the requests of the live connections. It only translates: the actual work and all checks are in the same
/// actions that the REST API uses.
/// </summary>
internal sealed class LiveRequests
{
    private readonly OwnAccount _ownAccount;
    private readonly ServerRequests _servers;
    private readonly ILogger<LiveRequests> _logger;

    public LiveRequests(OwnAccount ownAccount, ServerRequests servers, ILogger<LiveRequests> logger)
    {
        _ownAccount = ownAccount;
        _servers = servers;
        _logger = logger;
    }

    /// <summary>Carries out a request. Every request gets a reply, whatever happens.</summary>
    public async Task<Reply> AnswerAsync(Session session, Request request, CancellationToken cancellationToken)
    {
        Reply reply;
        try
        {
            reply = await RunAsync(session, request, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // A mistake in one request must not end the connection, because the app would only repeat it.
            NodeLog.RequestFailed(_logger, request.ContentCase, error);
            reply = Refuse(ErrorCode.Internal);
        }

        reply.RequestId = request.RequestId;
        return reply;
    }

    public static Reply Refuse(ErrorCode error, TimeSpan wait = default)
    {
        return new Reply { Error = error, WaitSeconds = (uint)Math.Ceiling(wait.TotalSeconds) };
    }

    private async Task<Reply> RunAsync(Session session, Request request, CancellationToken cancellationToken)
    {
        return request.ContentCase switch
        {
            Request.ContentOneofCase.ChangeUsername => await ChangeUsernameAsync(session, request, cancellationToken),
            _ => await _servers.TryAnswerAsync(session.Account, request, cancellationToken)
                ?? Refuse(ErrorCode.UnknownRequest),
        };
    }

    private async Task<Reply> ChangeUsernameAsync(
        Session session,
        Request request,
        CancellationToken cancellationToken)
    {
        if (!ActionId.TryRead(request.ActionId, out ActionId? action))
        {
            return Refuse(ErrorCode.InvalidRequest);
        }

        var change = new Login.ChangeUsernameRequest(request.ChangeUsername.NewUsername, request.ChangeUsername.Code);
        return ToReply(await _ownAccount.ChangeUsernameAsync(session, change, cancellationToken, action));
    }

    private static Reply ToReply(LoginProblem problem)
    {
        ErrorCode error = problem.Error switch
        {
            LoginError.None => ErrorCode.Unspecified,
            LoginError.WrongCode => ErrorCode.WrongCode,
            LoginError.TooManyTries => ErrorCode.TooManyTries,
            LoginError.InvalidUsername => ErrorCode.InvalidUsername,
            LoginError.UsernameTaken => ErrorCode.UsernameTaken,
            LoginError.TooManyUsernames => ErrorCode.TooManyUsernames,
            _ => throw new InvalidOperationException($"The live connection has no code for {problem.Error}."),
        };
        return Refuse(error, problem.Wait);
    }
}
