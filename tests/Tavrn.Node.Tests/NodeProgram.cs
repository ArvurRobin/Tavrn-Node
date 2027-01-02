using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Tavrn.Node.Tests;

/// <summary>
/// Starts the finished Node program, the way a system would. With the environment variable
/// TAVRN_NODE_PROGRAM, it starts the native program at that path instead of the normal build.
/// </summary>
internal sealed class NodeProgram : IDisposable
{
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    private readonly Process _process;
    private readonly string _dataFolder;
    private readonly ConcurrentQueue<string> _output = new();

    private NodeProgram(Process process, string dataFolder)
    {
        _process = process;
        _dataFolder = dataFolder;

        // Always read, because a full pipe would stop the Node.
        _process.OutputDataReceived += (_, line) => _output.Enqueue(line.Data ?? "");
        _process.BeginOutputReadLine();
    }

    public static NodeProgram Start(string dataFolder, IReadOnlyDictionary<string, string>? environment = null)
    {
        return StartWithArguments(dataFolder, ["--data-folder", dataFolder], environment);
    }

    public static NodeProgram StartWithArguments(
        string dataFolder,
        string[] arguments,
        IReadOnlyDictionary<string, string>? environment = null,
        params string[] input)
    {
        var start = new ProcessStartInfo(FindProgram(), arguments)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };

        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        Process process = Process.Start(start)!;
        foreach (string line in input)
        {
            process.StandardInput.WriteLine(line);
        }

        return new NodeProgram(process, dataFolder);
    }

    public async Task<string> ReadErrorOutputAsync(CancellationToken cancellationToken)
    {
        return await _process.StandardError.ReadToEndAsync(cancellationToken);
    }

    /// <summary>Waits until the program has ended, and returns what it wrote to the console.</summary>
    public async Task<(int ExitCode, string Output, string Errors)> FinishAsync(CancellationToken cancellationToken)
    {
        string errors = await ReadErrorOutputAsync(cancellationToken);
        int exitCode = await WaitForExitAsync(cancellationToken);
        return (exitCode, string.Join('\n', _output), errors);
    }

    /// <summary>Waits until the technical log contains the event that many times, and returns the log.</summary>
    public Task<string> WaitForLogAsync(string eventName, CancellationToken cancellationToken, int times = 1)
    {
        return TechnicalLogFile.WaitForAsync(_dataFolder, eventName, cancellationToken, times);
    }

    /// <summary>Waits until the console output contains the text.</summary>
    /// <exception cref="OperationCanceledException">The text did not appear in time.</exception>
    public async Task WaitForOutputAsync(string text, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_patience);
        while (!_output.Any(line => line.Contains(text, StringComparison.Ordinal)))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    public string ReadLog()
    {
        return TechnicalLogFile.Read(_dataFolder);
    }

    /// <summary>Asks the Node to stop, the way Linux does when a service is stopped.</summary>
    public void AskToStop()
    {
        string processId = _process.Id.ToString(CultureInfo.InvariantCulture);
        using Process kill = Process.Start("kill", ["-TERM", processId]);
        kill.WaitForExit();
    }

    /// <summary>Ends the Node at once, like a power cut.</summary>
    public void Kill()
    {
        _process.Kill(entireProcessTree: true);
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
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit();
            WaitForFiles();
        }

        _process.Dispose();
    }

    /// <summary>
    /// Waits until nothing uses the files of the Node any more. The process above is only the one that starts the Node.
    /// Windows ends the Node itself a moment later, and until then, its folder cannot be deleted.
    /// </summary>
    private void WaitForFiles()
    {
        if (OperatingSystem.IsWindows())
        {
            SpinWait.SpinUntil(() => !IsAnyFileInUse(), s_patience);
        }
    }

    private bool IsAnyFileInUse()
    {
        try
        {
            foreach (string path in Directory.EnumerateFiles(_dataFolder, "*", SearchOption.AllDirectories))
            {
                using FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            }

            return false;
        }
        catch (IOException)
        {
            return Directory.Exists(_dataFolder);
        }
    }

    private static string FindProgram()
    {
        string path = Environment.GetEnvironmentVariable("TAVRN_NODE_PROGRAM")
            ?? Path.Combine(AppContext.BaseDirectory, "Tavrn.Node");

        return OperatingSystem.IsWindows() && !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? path + ".exe"
            : path;
    }
}
