namespace Tavrn.Server.Tests;

/// <summary>Reads the technical log of a Server that may still be running.</summary>
internal static class TechnicalLogFile
{
    // Long enough for a slow build machine. A test that waits longer has failed and must not hang.
    private static readonly TimeSpan s_patience = TimeSpan.FromSeconds(15);

    /// <summary>Returns the content of the first log file, or nothing if there is none yet.</summary>
    public static string Read(string dataFolder)
    {
        string folder = Path.Combine(dataFolder, "logs");
        if (!Directory.Exists(folder) || Directory.GetFiles(folder) is not [string file, ..])
        {
            return "";
        }

        // The Server may be writing right now, so the file is opened without locking it.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Waits until the log contains the event that many times, and returns the log.</summary>
    /// <exception cref="OperationCanceledException">The event did not appear in time.</exception>
    public static async Task<string> WaitForAsync(
        string dataFolder,
        string eventName,
        CancellationToken cancellationToken,
        int times = 1)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_patience);

        while (true)
        {
            string log = Read(dataFolder);
            if (log.Split(eventName).Length > times)
            {
                return log;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }
}
