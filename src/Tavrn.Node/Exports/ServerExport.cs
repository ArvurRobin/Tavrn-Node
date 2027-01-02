using Microsoft.AspNetCore.Http;
using Tavrn.Node.Accounts;
using Tavrn.Node.ActionLogs;
using Tavrn.Node.Servers;
using Tavrn.Node.Web;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Exports;

/// <summary>
/// Sends an Admin everything that belongs to one Server, for example to keep it or to move to other software. Only the
/// second factor allows it, because a stolen device would otherwise give away every private channel.
/// </summary>
internal sealed class ServerExport
{
    private readonly ServerRequests _servers;
    private readonly SecondFactor _secondFactor;
    private readonly ExportArchive _archive;
    private readonly ExportSlots _slots;
    private readonly TimeProvider _time;

    public ServerExport(
        ServerRequests servers,
        SecondFactor secondFactor,
        ExportArchive archive,
        ExportSlots slots,
        TimeProvider time)
    {
        _servers = servers;
        _secondFactor = secondFactor;
        _archive = archive;
        _slots = slots;
        _time = time;
    }

    /// <summary>Answers a request with the archive.</summary>
    /// <exception cref="RefusedException">
    /// The person is no Admin of this Server, the code is wrong, or too many exports are running.
    /// </exception>
    public async Task AnswerAsync(HttpContext context, AccountId account, ServerId server)
    {
        ExportServerRequest? request = await JsonExchange.ReadAsync(context, ExportFormat.Default.ExportServerRequest);
        ServerContext.Require(request?.Code is not null, ErrorCode.InvalidRequest);
        bool isRunning = await _slots.TryRunAsync(account, async () =>
        {
            ServerNumber number = await AllowAsync(account, server, request!.Code, context.RequestAborted);
            await _archive.SendAsync(context, "tavrn-server.zip", Describe(number));
        });
        ServerContext.Require(isRunning, ErrorCode.TryAgain);
    }

    /// <summary>Says what belongs to a Server.</summary>
    public static ExportContent Describe(ServerNumber server)
    {
        return new ExportContent(
            ServerSections.All,
            ServerSections.FilesSql,
            Account: 0,
            new ExportPosition(server.Value, 0));
    }

    /// <summary>Checks who it is, and notes the export in the log of the Server.</summary>
    /// <exception cref="RefusedException">The person may not do that.</exception>
    public async Task<ServerNumber> AllowAsync(
        AccountId account,
        ServerId server,
        string code,
        CancellationToken cancellationToken)
    {
        // Checked first, so that nobody loses a code for nothing.
        ServerNumber number = await _servers.ReadAsync(
            account,
            server,
            context =>
            {
                ServerContext.Require(context.Access.IsAdmin, ErrorCode.NotAllowed);
                return context.Server;
            },
            cancellationToken);
        var entry = new ActionEntry(LoggedAction.ServerExported, account);
        Confirmation confirmation = await _secondFactor.ConfirmAsync(
            account,
            code,
            connection => ActionLogStore.Add(connection, number, entry, _time.GetUtcNow().ToUnixTimeMilliseconds()),
            cancellationToken);
        if (!confirmation.IsConfirmed)
        {
            throw new RefusedException(
                confirmation.Wait > TimeSpan.Zero ? ErrorCode.TooManyTries : ErrorCode.WrongCode,
                confirmation.Wait);
        }

        return number;
    }
}
