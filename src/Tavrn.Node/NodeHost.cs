using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Logging;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Settings;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Identity;
using Tavrn.Node.Legal;
using Tavrn.Node.Login;
using Tavrn.Node.Mail;
using Tavrn.Node.Reset;
using Tavrn.Node.Setup;
using Tavrn.Node.SignUp;
using Tavrn.Node.Web;

namespace Tavrn.Node;

/// <summary>Puts the parts of the Node together, runs them and stops them cleanly.</summary>
internal static class NodeHost
{
    private const string LogCategory = "Tavrn.Node";
    private const string ServiceName = "Tavrn Node";

    /// <summary>Runs until the system asks the Node to stop, and returns its exit code.</summary>
    /// <param name="options">What was asked for on the command line.</param>
    /// <param name="cancellationToken">Stops the Node as well. Used by tests.</param>
    public static async Task<int> RunAsync(StartOptions options, CancellationToken cancellationToken)
    {
        long startedAt = Stopwatch.GetTimestamp();

        if (!TryOpenDataFolder(options.DataFolder, out DataFolder? dataFolder))
        {
            return ExitCode.Failure;
        }

        if (!TryLoadSettings(dataFolder, out NodeSettings? settings))
        {
            return ExitCode.NeedsAttention;
        }

        // Before the database, so that a second, newer Node cannot change the database of a running one.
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
            (NodeKeys? keys, exitCode) = await OpenKeysAsync(dataFolder, database, cancellationToken);
            if (keys is null)
            {
                return exitCode;
            }

            using NodeKeys openKeys = keys;
            await using WebApplication host = BuildHost(dataFolder, settings, database, openKeys);
            return await ServeAsync(host, settings.Port, database.SchemaVersion, startedAt, cancellationToken);
        }
    }

    private static WebApplication BuildHost(
        DataFolder dataFolder,
        NodeSettings settings,
        Database database,
        NodeKeys keys)
    {
        // An empty builder reads no environment variables and no other files: settings.json is the only source.
        WebApplicationBuilder builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());

        // Both do nothing unless the Node was started as a service. Then they tell the system when the Node
        // is ready, and stop it cleanly when the system asks.
        builder.Services.AddSystemd();
        builder.Services.AddWindowsService(service => service.ServiceName = ServiceName);

        // After the lines above, because the Windows one adds a log of its own, which this replaces.
        builder.Logging.AddTechnicalLog(dataFolder.LogFolder, settings.KeepLogDays);
        builder.Services.AddSingleton(dataFolder);
        builder.Services.AddSingleton(database);
        builder.Services.AddSingleton(keys);
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<PasswordHasher>();
        builder.Services.AddSingleton<IAccounts, AccountService>();
        builder.Services.AddSingleton<NodeMail>();
        builder.Services.AddSingleton<InactiveAccounts>();
        builder.Services.AddHostedService<ExpiredEntryCleaner>();
        builder.Services.AddSingleton<LegalPage>();
        builder.Services.AddSingleton<SignUpPolicy>();
        builder.Services.AddSingleton<AuthenticatorTicket>();
        builder.Services.AddSingleton<NodeSignUp>();
        builder.Services.AddSingleton<SecondFactor>();
        builder.Services.AddSingleton<Sessions>();
        builder.Services.AddSingleton<NodeLogin>();
        builder.Services.AddSingleton<OwnAccount>();
        builder.Services.AddSingleton<OwnEmail>();
        builder.Services.AddSingleton<LoginReset>();
        builder.Services.AddSingleton<ApiGate>();
        builder.Services.AddSingleton<AccountAdministration>();
        builder.Services.AddSingleton<AccountCare>();
        builder.Services.AddSingleton<PersonalLinks>();
        builder.Services.AddSingleton<MailAdministration>();
        builder.Services.AddSingleton<NodeAdministration>();
        builder.Services.AddSingleton<ConnectionRule>();
        builder.Services.AddSingleton<SetupInvitation>();
        builder.Services.AddSingleton<NodeSetup>();
        builder.Services.AddSingleton(new PlainHttpRule(settings.VpnNetworks.Select(IPNetwork.Parse)));
        builder.AddWebServer(settings.Port);

        return builder.Build();
    }

    /// <summary>Starts the host, waits until the Node is asked to stop, and returns the exit code.</summary>
    private static async Task<int> ServeAsync(
        WebApplication host,
        int port,
        long schemaVersion,
        long startedAt,
        CancellationToken cancellationToken)
    {
        ILogger logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory);
        NodeSetup setup = host.Services.GetRequiredService<NodeSetup>();
        await setup.LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<LegalPage>().LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<SignUpPolicy>().LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<NodeMail>().LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<ConnectionRule>().LoadAsync(cancellationToken);
        host.UseWebServer(logger);

        string version = GetVersion();
        NodeLog.NodeStarting(logger, version);
        NodeLog.DatabaseOpened(logger, schemaVersion);

        if (!await TryStartAsync(host, logger, port, cancellationToken))
        {
            return ExitCode.Failure;
        }

        if (setup.IsOpen)
        {
            NodeLog.SetupNeeded(logger);
            setup.Announce(port);
        }

        long startDurationMs = (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
        NodeLog.NodeStarted(logger, port, startDurationMs);

        await host.WaitForShutdownAsync(cancellationToken);
        NodeLog.NodeStopped(logger);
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

    private static bool IsPortFree(DataFolder dataFolder, NodeSettings settings)
    {
        try
        {
            WebServer.EnsurePortIsFree(settings.Port);
            return true;
        }
        catch (SocketException)
        {
            // Usually another program, or a second Tavrn Node, already uses the port. The Node's own log does
            // not run yet, so this opens it for one line.
            using var log = new TechnicalLogProvider(dataFolder.LogFolder, settings.KeepLogDays, TimeProvider.System);
            ReportPort(log.CreateLogger(LogCategory), settings.Port);
            return false;
        }
    }

    private static void ReportPort(ILogger logger, int port)
    {
        NodeLog.PortUnavailable(logger, port);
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

    private static bool TryLoadSettings(DataFolder dataFolder, [NotNullWhen(true)] out NodeSettings? settings)
    {
        bool isLoaded = SettingsFile.TryLoadOrCreate(
            dataFolder.SettingsFile,
            NodeSettingsFormat.Default.NodeSettings,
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
        IReadOnlyList<SchemaChange> changes = SchemaChanges.FromAssembly(typeof(NodeHost).Assembly);
        try
        {
            if (Database.TryOpen(dataFolder.DatabaseFile, changes, TimeProvider.System, out database))
            {
                return true;
            }

            Console.Error.WriteLine(
                $"The database '{dataFolder.DatabaseFile}' was written by a newer version of the Tavrn Node. "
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

    /// <summary>Returns the keys, or nothing and the exit code if they cannot be used.</summary>
    private static async Task<(NodeKeys? Keys, int ExitCode)> OpenKeysAsync(
        DataFolder dataFolder,
        Database database,
        CancellationToken cancellationToken)
    {
        try
        {
            NodeKeysResult result = await new NodeKeyStore(dataFolder, database).OpenAsync(cancellationToken);
            if (result.Keys is not null)
            {
                return (result.Keys, ExitCode.Success);
            }

            Console.Error.WriteLine($"The data folder '{dataFolder.Path}' cannot be used: {result.Problem}");
            return (null, ExitCode.NeedsAttention);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SqliteException)
        {
            Console.Error.WriteLine($"The keys in '{dataFolder.Path}' cannot be used: {error.Message}");
            return (null, ExitCode.Failure);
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
        return typeof(NodeHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    }
}
