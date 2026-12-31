using Microsoft.Extensions.Logging;
using Tavrn.Node.Mail;

namespace Tavrn.Node;

/// <summary>
/// The fixed list of messages the program frame writes to the technical log. Each has fixed fields, so that
/// nothing private can slip in.
/// </summary>
internal static partial class NodeLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Starting version {Version}.")]
    public static partial void NodeStarting(ILogger logger, string version);

    [LoggerMessage(Level = LogLevel.Information, Message = "Database is open at schema version {SchemaVersion}.")]
    public static partial void DatabaseOpened(ILogger logger, long schemaVersion);

    [LoggerMessage(Level = LogLevel.Information, Message = "Started on port {Port} in {DurationMs} ms.")]
    public static partial void NodeStarted(ILogger logger, int port, long durationMs);

    [LoggerMessage(Level = LogLevel.Information, Message = "The Node still has to be set up.")]
    public static partial void SetupNeeded(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Port {Port} cannot be used.")]
    public static partial void PortUnavailable(ILogger logger, int port);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder with the web files is missing.")]
    public static partial void WebFilesMissing(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "An email could not be sent: {Result}.")]
    public static partial void MailFailed(ILogger logger, MailResult result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stopped.")]
    public static partial void NodeStopped(ILogger logger);
}
