using System.Globalization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Tavrn.Node.Accounts;
using Tavrn.Node.Login;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>The part of the REST API with which Node Admins look after the Servers.</summary>
internal static class ServerAdministrationEndpoints
{
    public static void MapServers(
        this RouteGroupBuilder api,
        ApiGate gate,
        ServerAdministration servers,
        ServerSupervision supervision)
    {
        api.MapGet("/servers", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await servers.SearchAsync(context.Request.Query["name"].ToString(), context.RequestAborted),
            AdministrationFormat.Default.FoundServers)));
        api.MapGet("/servers/settings", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await servers.ReadAsync(context.RequestAborted),
            AdministrationFormat.Default.ServerAdministrationState)));
        api.MapGet("/log", gate.ForNodeAdmins((context, _) => ReadLogAsync(context, servers)));

        api.MapChange(
            "/servers/creation",
            gate,
            AdministrationFormat.Default.ServerCreationRequest,
            servers.SaveCreationAsync);
        api.MapChange(
            "/servers/creators",
            gate,
            AdministrationFormat.Default.ServerCreatorRequest,
            servers.SetCreatorAsync);
        api.MapChange(
            "/servers/settings",
            gate,
            AdministrationFormat.Default.AdministeredSetting,
            servers.SaveSettingAsync);
        api.MapChange(
            "/servers/limit",
            gate,
            AdministrationFormat.Default.ServerLimitRequest,
            supervision.SaveLimitAsync);
        api.MapChange(
            "/servers/suspend",
            gate,
            AdministrationFormat.Default.ServerActionRequest,
            supervision.SuspendAsync);
        api.MapChange(
            "/servers/lift-suspension",
            gate,
            AdministrationFormat.Default.ServerActionRequest,
            supervision.LiftSuspensionAsync);
        api.MapChange(
            "/servers/delete",
            gate,
            AdministrationFormat.Default.ServerActionRequest,
            supervision.DeleteAsync);
        api.MapChange(
            "/servers/restore",
            gate,
            AdministrationFormat.Default.ServerActionRequest,
            supervision.RestoreAsync);
        api.MapChange(
            "/servers/owner",
            gate,
            AdministrationFormat.Default.NameOwnerRequest,
            supervision.NameOwnerAsync);
    }

    /// <summary>Connects a web address with a change that a Node Admin makes.</summary>
    private static void MapChange<TRequest>(
        this RouteGroupBuilder api,
        string path,
        ApiGate gate,
        JsonTypeInfo<TRequest> format,
        Func<AccountId, TRequest, CancellationToken, Task<AdministrationError>> change)
        where TRequest : class
    {
        api.MapPost(path, gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            format,
            request => change(session.Account, request, context.RequestAborted))));
    }

    private static async Task ReadLogAsync(HttpContext context, ServerAdministration servers)
    {
        // Anything that is no number starts with the newest entries.
        _ = long.TryParse(
            context.Request.Query["before"],
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out long before);
        await JsonExchange.AnswerAsync(
            context,
            await servers.ReadLogAsync(before, context.RequestAborted),
            AdministrationFormat.Default.NodeLogPage);
    }
}
