using System.Diagnostics;

namespace Tavrn.Server.Tests;

/// <summary>
/// Starts the finished Server program, the way a system would. With the environment variable
/// TAVRN_SERVER_PROGRAM, it starts the native program at that path instead of the normal build.
/// </summary>
internal sealed class ServerProgram : IDisposable
{
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    private readonly Process _process;
    private readonly string _dataFolder;

    private ServerProgram(Process process, string dataFolder)
    {
        _process = process;
        _dataFolder = dataFolder;
    }

    public static ServerProgram Start(string dataFolder, IReadOnlyDictionary<string, string>? environment = null)
    {
        return StartWithArguments(dataFolder, ["--data-folder", dataFolder], environment);
    }

    public static ServerProgram StartWithArguments(
        string dataFolder,
        string[] arguments,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var start = new ProcessStartInfo(FindProgram(), arguments)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };

        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        Process process = Process.Start(start)!;

        // Nobody reads the console output here. Without this, a full pipe would stop the Server.
        process.OutputDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        return new ServerProgram(process, dataFolder);
    }

    public async Task<string> ReadErrorOutputAsync(CancellationToken cancellationToken)
    {
        return await _process.StandardError.ReadToEndAsync(cancellationToken);
    }

    /// <summary>Waits until the technical log contains the event that many times, and returns the log.</summary>
    public async Task<string> WaitForLogAsync(string eventName, CancellationToken cancellationToken, int times = 1)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_patience);

        while (true)
        {
            string log = ReadLog();
            if (log.Split(eventName).Length > times)
            {
                return log;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    public string ReadLog()
    {
        string folder = Path.Combine(_dataFolder, "logs");
        if (!Directory.Exists(folder) || Directory.GetFiles(folder) is not [string file, ..])
        {
            return "";
        }

        // The Server may still be writing, so the file is opened without locking it.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Asks the Server to stop, the way Linux does when a service is stopped.</summary>
    public void AskToStop()
    {
        using Process kill = Process.Start("kill", ["-TERM", _process.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        kill.WaitForExit();
    }

    /// <summary>Ends the Server at once, like a power cut.</summary>
    public void Kill()
    {
        _process.Kill();
    }

    public async Task<int> WaitForExitAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_patience);
        await _process.WaitForExitAsync(timeout.Token);
        return _process.ExitCode;
    }

    public void Dispose()
    {
        if (!_process.HasExited)
        {
            _process.Kill();
            _process.WaitForExit();
        }

        _process.Dispose();
    }

    private static string FindProgram()
    {
        string path = Environment.GetEnvironmentVariable("TAVRN_SERVER_PROGRAM")
            ?? Path.Combine(AppContext.BaseDirectory, "Tavrn.Server");

        return OperatingSystem.IsWindows() && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? path + ".exe"
            : path;
    }
}
