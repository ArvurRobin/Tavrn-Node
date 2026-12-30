using Microsoft.Extensions.Logging;

namespace Tavrn.Server;

/// <summary>
/// The fixed list of messages the program frame writes to the technical log. Each has fixed fields, so that
/// nothing private can slip in.
/// </summary>
internal static partial class ServerLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Starting version {Version}.")]
    public static partial void ServerStarting(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is open at schema version {SchemaVersion}.")]
    public static partial void DatabaseOpened(ILogger logger, long schemaVersion);

    [LoggerMessage(Level = LogLevel.Information, Message = "Started in {DurationMs} ms.")]
    public static partial void ServerStarted(ILogger logger, long durationMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stopped.")]
    public static partial void ServerStopped(ILogger logger);
}
