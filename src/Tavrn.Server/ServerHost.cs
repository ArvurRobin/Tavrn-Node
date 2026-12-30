using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Logging;
using Tavrn.Hosting.Settings;
using Tavrn.Hosting.Storage;
using Tavrn.Server.Web;

namespace Tavrn.Server;

/// <summary>Puts the parts of the Server together, runs them and stops them cleanly.</summary>
internal static class ServerHost
{
    private const string LogCategory = "Tavrn.Server";
    private const string ServiceName = "Tavrn Server";

    /// <summary>Runs until the system asks the Server to stop, and returns its exit code.</summary>
    /// <param name="options">What was asked for on the command line.</param>
    /// <param name="cancellationToken">Stops the Server as well. Used by tests.</param>
    public static async Task<int> RunAsync(StartOptions options, CancellationToken cancellationToken)
    {
        long startedAt = Stopwatch.GetTimestamp();

        if (!TryOpenDataFolder(options.DataFolder, out DataFolder? dataFolder))
        {
            return ExitCode.Failure;
        }

        if (!TryLoadSettings(dataFolder, out ServerSettings? settings))
        {
            return ExitCode.NeedsAttention;
        }

        // Before the database, so that a second, newer Server cannot change the database of a running one.
        if (!IsPortFree(dataFolder, settings))
        {
            return ExitCode.Failure;
        }

        if (!TryOpenDatabase(dataFolder, out Database? database, out int exitCode))
        {
            return exitCode;
        }

        // The database closes last, after everything that uses it has stopped.
        await using (database)
        {
            await using WebApplication host = BuildHost(dataFolder, settings, database);
            return await ServeAsync(host, settings.Port, database.SchemaVersion, startedAt, cancellationToken);
        }
    }

    private static WebApplication BuildHost(DataFolder dataFolder, ServerSettings settings, Database database)
    {
        // An empty builder reads no environment variables and no other files: settings.json is the only source.
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        // Both do nothing unless the Server was started as a service. Then they tell the system when the Server
        // is ready, and stop it cleanly when the system asks.
        builder.Services.AddSystemd();
        builder.Services.AddWindowsService(service => service.ServiceName = ServiceName);

        // After the lines above, because the Windows one adds a log of its own, which this replaces.
        builder.Logging.AddTechnicalLog(dataFolder.LogFolder, settings.KeepLogDays);
        builder.Services.AddSingleton(database);
        builder.AddWebServer(settings.Port);

        return builder.Build();
    }

    /// <summary>Starts the host, waits until the Server is asked to stop, and returns the exit code.</summary>
    private static async Task<int> ServeAsync(
        WebApplication host,
        int port,
        long schemaVersion,
        long startedAt,
        CancellationToken cancellationToken)
    {
        ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        host.UseWebServer(logger);

        string version = GetVersion();
        ServerLog.ServerStarting(logger, version);
        ServerLog.DatabaseOpened(logger, schemaVersion);

        if (!await TryStartAsync(host, logger, port, cancellationToken))
        {
            return ExitCode.Failure;
        }

        long startDurationMs = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        ServerLog.ServerStarted(logger, port, startDurationMs);

        await host.WaitForShutdownAsync(cancellationToken);
        ServerLog.ServerStopped(logger);
        return ExitCode.Success;
    }

    private static async Task<bool> TryStartAsync(
        WebApplication host,
        ILogger logger,
        int port,
        CancellationToken cancellationToken)
    {
        try
        {
            await host.StartAsync(cancellationToken);
            return true;
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            // Rare, because the port was free a moment ago.
            ReportPort(logger, port);
            return false;
        }
    }

    private static bool IsPortFree(DataFolder dataFolder, ServerSettings settings)
    {
        try
        {
            WebServer.EnsurePortIsFree(settings.Port);
            return true;
        }
        catch (SocketException)
        {
            // Usually another program, or a second Tavrn Server, already uses the port. The Server's own log does
            // not run yet, so this opens it for one line.
            using var log = new TechnicalLogProvider(dataFolder.LogFolder, settings.KeepLogDays, TimeProvider.System);
            ReportPort(log.CreateLogger(LogCategory), settings.Port);
            return false;
        }
    }

    private static void ReportPort(ILogger logger, int port)
    {
        ServerLog.PortUnavailable(logger, port);
        Console.Error.WriteLine($"Port {port} cannot be used. Is another program using it?");
    }

    private static bool TryOpenDataFolder(string path, [NotNullWhen(true)] out DataFolder? dataFolder)
    {
        try
        {
            dataFolder = DataFolder.Open(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The log lives inside this folder, so the console is the only place left to say it.
            Console.Error.WriteLine($"The data folder '{path}' cannot be used: {error.Message}");
            dataFolder = null;
            return false;
        }
    }

    private static bool TryLoadSettings(DataFolder dataFolder, [NotNullWhen(true)] out ServerSettings? settings)
    {
        bool isLoaded = SettingsFile.TryLoadOrCreate(
            dataFolder.SettingsFile,
            ServerSettingsFormat.Default.ServerSettings,
            out settings,
            out string? problem);

        problem ??= settings?.FindProblem();
        if (isLoaded && settings is not null && problem is null)
        {
            return true;
        }

        Console.Error.WriteLine($"The settings file '{dataFolder.SettingsFile}' cannot be used: {problem}");
        settings = null;
        return false;
    }

    private static bool TryOpenDatabase(
        DataFolder dataFolder,
        [NotNullWhen(true)] out Database? database,
        out int exitCode)
    {
        exitCode = ExitCode.Success;
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(ServerHost).Assembly);
        try
        {
            if (Database.TryOpen(dataFolder.DatabaseFile, changes, TimeProvider.System, out database))
            {
                return true;
            }

            Console.Error.WriteLine(
                $"The database '{dataFolder.DatabaseFile}' was written by a newer version of the Tavrn Server. "
                + "Start that version, or restore the backup made before the update.");
            exitCode = ExitCode.NeedsAttention;
            return false;
        }
        catch (SqliteException error)
        {
            Console.Error.WriteLine($"The database '{dataFolder.DatabaseFile}' cannot be opened: {error.Message}");
            database = null;
            exitCode = IsDamaged(error) ? ExitCode.NeedsAttention : ExitCode.Failure;
            return false;
        }
    }

    /// <summary>Other errors, such as a full disk or a locked file, can go away by themselves.</summary>
    private static bool IsDamaged(SqliteException error)
    {
        const int Corrupt = 11;
        const int NotADatabase = 26;
        return error.SqliteErrorCode is Corrupt or NotADatabase;
    }

    private static string GetVersion()
    {
        return typeof(ServerHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    }
}
