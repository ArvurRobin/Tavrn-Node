using System.Buffers;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Files;

namespace Tavrn.Node.Exports;

/// <summary>
/// Sends an export as one ZIP file: the data as JSON, and the files as they are. It is written straight into the
/// answer: no copy lies on the disk that someone else could find, and even a large one needs little memory.
/// </summary>
internal sealed class ExportArchive
{
    private const int RowsPerPart = 200;
    private const int PieceBytes = 64 * 1024;

    // Someone with a very slow connection must not keep a place for ever. This is the time for one piece.
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(30);

    private readonly Database _database;
    private readonly ContentFolder _folder;
    private readonly TimeProvider _time;
    private readonly TimeSpan _patience;

    /// <param name="database">Has the data.</param>
    /// <param name="folder">Has the files.</param>
    /// <param name="time">The clock.</param>
    /// <param name="patience">Only changed by tests, which do not want to wait.</param>
    public ExportArchive(Database database, ContentFolder folder, TimeProvider time, TimeSpan? patience = null)
    {
        _patience = patience ?? s_patience;
        _database = database;
        _folder = folder;
        _time = time;
    }

    /// <summary>Sends the archive as the answer to a request.</summary>
    /// <param name="context">The request.</param>
    /// <param name="name">How the file is called, without special characters.</param>
    /// <param name="content">What is in it.</param>
    public async Task SendAsync(HttpContext context, string name, ExportContent content)
    {
        context.Response.ContentType = "application/zip";
        context.Response.Headers.ContentDisposition = $"attachment; filename=\"{name}\"";
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            await WriteAsync(context.Response.Body, content, context.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            // The person is gone or too slow. Breaking the connection shows the browser that the file is incomplete.
            context.Abort();
        }
    }

    /// <summary>Writes the whole archive into a stream.</summary>
    /// <exception cref="OperationCanceledException">The stream takes too long.</exception>
    public async Task WriteAsync(Stream target, ExportContent content, CancellationToken cancellationToken)
    {
        using var patience = new CancellationTokenSource(_patience, _time);
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, patience.Token);

        // Not closed after an error. That would write the end of the archive, and a part would look like everything.
        ZipArchive archive = await ZipArchive.CreateAsync(
            target,
            ZipArchiveMode.Create,
            leaveOpen: true,
            entryNameEncoding: null,
            ending.Token);
        await WriteDataAsync(archive, content, patience, ending.Token);

        ExportPosition position = content.Start;
        while (await ListFilesAsync(content, position, ending.Token) is { Count: > 0 } files)
        {
            foreach (ExportedFile file in files)
            {
                await WriteFileAsync(archive, file, patience, ending.Token);
            }

            position = files[^1].Position;
        }

        await archive.DisposeAsync();
    }

    private async Task WriteDataAsync(
        ZipArchive archive,
        ExportContent content,
        CancellationTokenSource patience,
        CancellationToken cancellationToken)
    {
        ZipArchiveEntry entry = CreateEntry(archive, "data.json", CompressionLevel.Fastest);
        Stream target = await entry.OpenAsync(cancellationToken);

        // The writer only fills memory, so no reading connection of the database ever waits for the network.
        var part = new ArrayBufferWriter<byte>();
        await using var json = new Utf8JsonWriter(part, ExportWriter.Options);
        json.WriteStartObject();
        json.WriteString("exportedAt", _time.GetUtcNow());
        foreach (ExportSection section in content.Sections)
        {
            json.WriteStartArray(section.Name);
            ExportPosition? position = content.Start;
            while (position is not null)
            {
                ExportPosition current = position;
                position = await _database.ReadAsync(
                    connection => WritePart(connection, json, section, content.Account, current),
                    cancellationToken);
                json.Flush();
                patience.CancelAfter(_patience);
                await target.WriteAsync(part.WrittenMemory, cancellationToken);
                part.ResetWrittenCount();
            }

            json.WriteEndArray();
        }

        json.WriteEndObject();
        json.Flush();
        await target.WriteAsync(part.WrittenMemory, cancellationToken);
        await target.DisposeAsync();
    }

    /// <returns>Where the next part begins, or nothing if this was the last one.</returns>
    private static ExportPosition? WritePart(
        SqliteConnection connection,
        Utf8JsonWriter json,
        ExportSection section,
        long account,
        ExportPosition position)
    {
        List<ExportPosition> rows = connection.ReadAll(
            section.Sql,
            row =>
            {
                ExportWriter.WriteRow(json, row);
                return new ExportPosition(row.GetInt64(0), row.GetInt64(1));
            },
            ("$account", account),
            ("$server", position.Server),
            ("$item", position.Item),
            ("$most", RowsPerPart));
        return section.IsLong && rows.Count == RowsPerPart ? rows[^1] : null;
    }

    private async Task<List<ExportedFile>> ListFilesAsync(
        ExportContent content,
        ExportPosition position,
        CancellationToken cancellationToken)
    {
        return await _database.ReadAsync(
            connection => connection.ReadAll(
                content.FilesSql,
                ExportedFile.Read,
                ("$account", content.Account),
                ("$server", position.Server),
                ("$item", position.Item),
                ("$most", RowsPerPart)),
            cancellationToken);
    }

    private async Task WriteFileAsync(
        ZipArchive archive,
        ExportedFile file,
        CancellationTokenSource patience,
        CancellationToken cancellationToken)
    {
        await using FileStream? source = _folder.TryOpen(file.Hash);
        if (source is null)
        {
            // Someone has deleted it a moment ago.
            return;
        }

        // Pictures and videos are already compressed. Trying it again would only take time.
        ZipArchiveEntry entry = CreateEntry(archive, file.ArchiveName, CompressionLevel.NoCompression);
        Stream target = await entry.OpenAsync(cancellationToken);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(PieceBytes);
        try
        {
            int length;
            while ((length = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                patience.CancelAfter(_patience);
                await target.WriteAsync(buffer.AsMemory(0, length), cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        await target.DisposeAsync();
    }

    private ZipArchiveEntry CreateEntry(ZipArchive archive, string name, CompressionLevel compression)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, compression);
        entry.LastWriteTime = _time.GetUtcNow();
        return entry;
    }
}
