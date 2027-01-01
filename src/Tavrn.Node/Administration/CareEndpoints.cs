using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Tavrn.Node.Login;
using Tavrn.Node.Web;

namespace Tavrn.Node.Administration;

/// <summary>The part of the REST API that keeps the Node safe and up to date: backups and updates.</summary>
internal static class CareEndpoints
{
    public static void MapBackups(this RouteGroupBuilder api, ApiGate gate, BackupAdministration backups)
    {
        api.MapGet("/backups", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await backups.ReadAsync(context.RequestAborted),
            AdministrationFormat.Default.BackupState)));
        api.MapPost("/backups", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.SaveBackupRequest,
            request => backups.SaveAsync(session, request, context.RequestAborted))));
        api.MapPost("/backups/start", gate.ForNodeAdmins(async (context, session) =>
        {
            AdministrationError error = await backups.StartAsync(session, context.RequestAborted);
            await AdministrationAnswer.FinishAsync(context, error);
        }));
        api.MapPost("/backups/recovery-file", gate.ForNodeAdmins((context, session) =>
            AdministrationAnswer.AnswerAsync(
                context,
                AdministrationFormat.Default.RecoveryFileRequest,
                request => backups.CreateRecoveryFileAsync(session, request, context.RequestAborted),
                AdministrationFormat.Default.CreatedRecoveryFile)));
    }

    public static void MapUpdates(this RouteGroupBuilder api, ApiGate gate, UpdateAdministration updates)
    {
        api.MapGet("/updates", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await updates.ReadAsync(context.RequestAborted),
            AdministrationFormat.Default.UpdateState)));
        api.MapPost("/updates", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.UpdateSettings,
            request => updates.SaveAsync(session, request, context.RequestAborted))));
        api.MapPost("/updates/check", gate.ForNodeAdmins(async (context, _) => await JsonExchange.AnswerAsync(
            context,
            await updates.CheckAsync(context.RequestAborted),
            AdministrationFormat.Default.UpdateState)));
        api.MapPost("/updates/install", gate.ForNodeAdmins((context, session) => AdministrationAnswer.ChangeAsync(
            context,
            AdministrationFormat.Default.InstallUpdateRequest,
            request => updates.InstallAsync(session, request, context.RequestAborted))));
    }
}
