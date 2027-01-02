using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;
using Tavrn.Node.Accounts;
using Tavrn.Node.Repositories;
using Tavrn.Node.Servers;
using Tavrn.Node.Web;
using Tavrn.Protocol;
using Tavrn.Protocol.Messages;

namespace Tavrn.Node.Files;

/// <summary>
/// Hands out files to people who may see them. Who can read a message can have its files, if the Server also allows to
/// download files there. It is checked again for each download, so an address alone is worth nothing.
/// </summary>
internal sealed class FileDownloads
{
    private readonly ServerRequests _servers;
    private readonly ContentFolder _folder;

    public FileDownloads(ServerRequests servers, ContentFolder folder)
    {
        _servers = servers;
        _folder = folder;
    }

    /// <summary>Sends a file of a message, or the part that the app has asked for.</summary>
    /// <exception cref="RefusedException">There is no such file for this member.</exception>
    public async Task SendFileAsync(HttpContext context, AccountId account, ServerId server, ulong file)
    {
        FileContent content = await _servers.ReadAsync(
            account,
            server,
            member => FindFile(member, (long)file),
            context.RequestAborted);
        await SendAsync(context, content);
    }

    /// <summary>Sends the picture of a sticker, GIF or custom emoji.</summary>
    /// <exception cref="RefusedException">There is no such item for this member.</exception>
    public async Task SendItemAsync(HttpContext context, AccountId account, ServerId server, ulong item)
    {
        FileContent? content = await _servers.ReadAsync(
            account,
            server,
            member => ItemStore.FindContent(member.Connection, member.Server, (long)item),
            context.RequestAborted);
        ServerContext.Require(content is not null, ErrorCode.NotFound);
        await SendAsync(context, content!);
    }

    /// <summary>Sends the thumbnail of a channel to those who see the channel.</summary>
    /// <exception cref="RefusedException">There is no such thumbnail for this member.</exception>
    public async Task SendThumbnailAsync(HttpContext context, AccountId account, ServerId server, ulong thumbnail)
    {
        FoundAttachment? found = await _servers.ReadAsync(
            account,
            server,
            member => ThumbnailStore.Find(member.Connection, member.Server, (long)thumbnail)
                is FoundAttachment one && member.Access.CanSee(one.Channel) ? one : null,
            context.RequestAborted);
        ServerContext.Require(found is not null, ErrorCode.NotFound);
        await SendAsync(context, found!.Content);
    }

    private static FileContent FindFile(ServerContext member, long file)
    {
        FoundAttachment? found = AttachmentStore.Find(member.Connection, member.Server, file);
        ServerContext.Require(found is not null, ErrorCode.NotFound);
        member.RequireReadable(found!.Channel);
        member.RequireInChannel(found.Channel, Permission.Files, PermissionLevels.FilesDownload);
        return found.Content;
    }

    private async Task SendAsync(HttpContext context, FileContent content)
    {
        FileStream? file = _folder.TryOpen(content.Hash);
        ServerContext.Require(file is not null, ErrorCode.NotFound);

        WebServer.AddProtection(context.Response.Headers);

        // Even if someone manages to disguise a page as a picture, it can do nothing.
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'none'";

        // Browsers keep it, but ask each time whether it is still there for this person. The content of an ID never
        // changes, so the ID is enough to recognise it. The hash would reveal that two files are the same.
        context.Response.Headers.CacheControl = "private, no-cache";
        var tag = new EntityTagHeaderValue($"\"{content.Id.ToString(CultureInfo.InvariantCulture)}\"");

        // Only what is harmless opens in the browser. Everything else is saved.
        var disposition = new ContentDispositionHeaderValue(
            content.Type == MediaType.Unknown ? "attachment" : "inline");
        disposition.SetHttpFileName(content.Name);
        context.Response.Headers.ContentDisposition = disposition.ToString();

        // Closes the file as well, and answers requests for a part of it.
        await TypedResults.Stream(
            file!,
            MediaTypes.GetName(content.Type),
            entityTag: tag,
            enableRangeProcessing: true).ExecuteAsync(context);
    }
}
