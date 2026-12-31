using System.Text;
using Tavrn.Hosting.Security;
using Tavrn.Hosting.Storage;

namespace Tavrn.Node.Setup;

/// <summary>
/// Gives the setup code to the person at the machine. Each start makes a new code, so one from an old console output
/// is useless.
/// </summary>
internal sealed class SetupInvitation
{
    private readonly string _file;
    private readonly OneTimeCode _code = OneTimeCode.Create();

    public SetupInvitation(DataFolder dataFolder)
    {
        _file = Path.Combine(dataFolder.Path, "setup-code.txt");
    }

    public bool IsCode(string entered)
    {
        return _code.Matches(entered);
    }

    /// <summary>
    /// Shows the code in the console, and writes it to a file for a Node that runs as a service without one.
    /// </summary>
    /// <remarks>Never uses the technical log, because its files are kept for days.</remarks>
    public void Announce(int port)
    {
        // One call, so that lines of the log cannot come in between.
        Console.Out.WriteLine($"""

            This Node is not set up yet. Open its address in a browser, on this machine http://localhost:{port}
            Then enter the setup code {_code.Reveal()}
            It is also in the file '{_file}'.

            """);
        try
        {
            DurableFile.Replace(_file, Encoding.UTF8.GetBytes(_code.Reveal() + Environment.NewLine));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The console has already shown the code, so this must not stop the Node.
            Console.Error.WriteLine($"The setup code could not be written to '{_file}': {error.Message}");
        }
    }

    /// <summary>Deletes the file once nobody needs the code any more.</summary>
    public void Withdraw()
    {
        try
        {
            File.Delete(_file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Harmless: a Node that is set up accepts no setup code. The next start tries again.
        }
    }
}
