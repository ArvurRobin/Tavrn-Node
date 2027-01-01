using System.Buffers;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Exports;

/// <summary>
/// Sends people everything that the Node stores about them, as one JSON file. It is written straight into the answer:
/// no copy lies on the disk that someone else could find, and even a large one needs little memory.
/// </summary>
internal sealed class AccountExport
{
    private const int RowsPerPart = 200;

    // The disk also has to serve everyone else.
    private const int MostAtOnce = 2;

    // Someone with a very slow connection must not block the others for ever.
    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(30);

    private readonly Database _database;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly HashSet<AccountId> _running = [];

    public AccountExport(Database database, TimeProvider time)
    {
        _database = database;
        _time = time;
    }

    /// <summary>
    /// Runs an export if there is a place for it. Only a few can run at once, and one of each account.
    /// </summary>
    /// <returns>False if the person has to try again later.</returns>
    public async Task<bool> TryRunAsync(AccountId account, Func<Task> run)
    {
        lock (_lock)
        {
            if (_running.Count >= MostAtOnce || !_running.Add(account))
            {
                return false;
            }
        }

        try
        {
            await run();
            return true;
        }
        finally
        {
            lock (_lock)
            {
                _running.Remove(account);
            }
        }
    }

    /// <summary>Sends the file as the answer to a request.</summary>
    public async Task SendAsync(HttpContext context, AccountId account)
    {
        context.Response.ContentType = "application/json";
        context.Response.Headers.ContentDisposition = "attachment; filename=\"tavrn-data.json\"";
        context.Response.Headers.CacheControl = "no-store";

        using var patience = new CancellationTokenSource(s_patience, _time);
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, patience.Token);
        await WriteAsync(context.Response.Body, account, ending.Token);
    }

    /// <summary>Writes the whole file into a stream.</summary>
    public async Task WriteAsync(Stream target, AccountId account, CancellationToken cancellationToken)
    {
        // The writer only fills memory, so no reading connection of the database ever waits for the network.
        var part = new ArrayBufferWriter<byte>();
        await using var json = new Utf8JsonWriter(part, ExportWriter.Options);
        json.WriteStartObject();
        json.WriteString("exportedAt", _time.GetUtcNow());
        foreach (ExportSection section in ExportSections.All)
        {
            json.WriteStartArray(section.Name);
            var position = new ExportPosition(0, 0);
            while (position is not null)
            {
                ExportPosition current = position;
                position = await _database.ReadAsync(
                    connection => WritePart(connection, json, section, account, current),
                    cancellationToken);
                json.Flush();
                await target.WriteAsync(part.WrittenMemory, cancellationToken);
                part.ResetWrittenCount();
            }

            json.WriteEndArray();
        }

        json.WriteEndObject();
        json.Flush();
        await target.WriteAsync(part.WrittenMemory, cancellationToken);
    }

    /// <returns>Where the next part begins, or nothing if this was the last one.</returns>
    private static ExportPosition? WritePart(
        SqliteConnection connection,
        Utf8JsonWriter json,
        ExportSection section,
        AccountId account,
        ExportPosition position)
    {
        List<ExportPosition> rows = connection.ReadAll(
            section.Sql,
            reader =>
            {
                ExportWriter.WriteRow(json, reader);
                return new ExportPosition(reader.GetInt64(0), reader.GetInt64(1));
            },
            ("$account", account.Value),
            ("$server", position.Server),
            ("$item", position.Item),
            ("$most", RowsPerPart));
        return section.IsLong && rows.Count == RowsPerPart ? rows[^1] : null;
    }
}
