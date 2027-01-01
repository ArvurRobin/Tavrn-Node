using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tavrn.Hosting.Logging;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;
using Tavrn.Node.Accounts;
using Tavrn.Node.Administration;
using Tavrn.Node.Chat;
using Tavrn.Node.Exports;
using Tavrn.Node.Gateway;
using Tavrn.Node.Identity;
using Tavrn.Node.Legal;
using Tavrn.Node.Login;
using Tavrn.Node.Mail;
using Tavrn.Node.Reports;
using Tavrn.Node.Reset;
using Tavrn.Node.Servers;
using Tavrn.Node.Servers.Access;
using Tavrn.Node.Setup;
using Tavrn.Node.SignUp;
using Tavrn.Node.Web;
using Tavrn.Protocol;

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

        if (!DataFolderOpener.TryOpenDataFolder(options.DataFolder, out DataFolder? dataFolder))
        {
            return ExitCode.Failure;
        }

        if (!DataFolderOpener.TryLoadSettings(dataFolder, out NodeSettings? settings))
        {
            return ExitCode.NeedsAttention;
        }

        // Before the database, so that a second, newer Node cannot change the database of a running one.
        if (!IsPortFree(dataFolder, settings))
        {
            return ExitCode.Failure;
        }

        if (!DataFolderOpener.TryOpenDatabase(dataFolder, out Database? database, out int exitCode))
        {
            return exitCode;
        }

        // The database closes last, after everything that uses it has stopped.
        await using (database)
        {
            (NodeKeys? keys, exitCode) = await DataFolderOpener.OpenKeysAsync(dataFolder, database, cancellationToken);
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
        builder.Services.AddSingleton<ServerAdministration>();
        builder.Services.AddSingleton<ReportAdministration>();
        builder.Services.AddSingleton<AccountDataAdministration>();
        builder.Services.AddSingleton<AccountExport>();
        builder.Services.AddSingleton<PublicReports>();
        builder.Services.AddSingleton<ConnectionRule>();
        builder.Services.AddSingleton<NodeCertificate>();
        builder.Services.AddSingleton<Permissions>();
        builder.Services.AddSingleton<MessageLimits>();
        builder.Services.AddSingleton<ServerServices>();
        builder.Services.AddSingleton<ServerRequests>();
        builder.Services.AddHostedService<MessageRemover>();
        builder.Services.AddGateway();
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
        await host.Services.GetRequiredService<EventFeed>().LoadAsync(cancellationToken);
        host.UseWebServer(logger);

        string version = GetVersion();
        KeyFingerprint fingerprint = host.Services.GetRequiredService<NodeCertificate>().Fingerprint;
        NodeLog.NodeStarting(logger, version);
        NodeLog.DatabaseOpened(logger, schemaVersion);
        NodeLog.KeyInUse(logger, fingerprint);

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

    private static string GetVersion()
    {
        return typeof(NodeHost).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
    }
}
