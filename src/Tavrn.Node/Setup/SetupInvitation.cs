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

    public SetupInvitation(DataFolder dataFolder)
    {
        _file = Path.Combine(dataFolder.Path, "setup-code.txt");
    }

    /// <summary>The setup page asks for this code.</summary>
    public SetupCode Code { get; } = SetupCode.Create();

    /// <summary>
    /// Shows the code in the console, and writes it to a file for a Node that runs as a service without one.
    /// </summary>
    /// <remarks>Never uses the technical log, because its files are kept for days.</remarks>
    public void Announce()
    {
        Console.Out.WriteLine($"This Node is not set up yet. Its setup code is {Code.Reveal()}");
        try
        {
            DurableFile.Replace(_file, Encoding.UTF8.GetBytes(Code.Reveal() + Environment.NewLine));
            Console.Out.WriteLine($"The code is also in the file '{_file}'.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The console has already shown the code, so this must not stop the Node.
            Console.Error.WriteLine($"The setup code could not be written to '{_file}': {error.Message}");
        }
    }
}
