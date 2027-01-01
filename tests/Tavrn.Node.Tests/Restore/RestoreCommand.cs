using Microsoft.Data.Sqlite;
using Tavrn.Hosting.Storage;
using Tavrn.Testing;
using Xunit;

namespace Tavrn.Node.Tests.Restore;

/// <summary>Another machine: an empty folder in which the finished program restores a Node.</summary>
internal sealed class RestoreCommand : IDisposable
{
    private readonly TemporaryFolder _temporary = new();

    private static CancellationToken TestEnd => TestContext.Current.CancellationToken;

    public string Folder => _temporary.Path;

    public string PathOf(string name)
    {
        return _temporary.File(name);
    }

    /// <summary>Runs the command, and types the password if there is one.</summary>
    public async Task<(int ExitCode, string Output, string Errors)> RunAsync(
        string? password,
        params string[] arguments)
    {
        return await RunInAsync(Folder, password, arguments);
    }

    /// <inheritdoc cref="RunAsync" />
    public static async Task<(int ExitCode, string Output, string Errors)> RunInAsync(
        string folder,
        string? password,
        params string[] arguments)
    {
        using NodeProgram program = NodeProgram.StartWithArguments(
            folder,
            [.. arguments, "--data-folder", folder],
            environment: null,
            password is null ? [] : [password, password]);
        return await program.FinishAsync(TestEnd);
    }

    /// <summary>Reads one value from the restored database.</summary>
    public object? Read(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={PathOf("tavrn.db")};Pooling=False");
        connection.Open();
        return connection.ReadValue(sql);
    }

    public void Dispose()
    {
        _temporary.Dispose();
    }
}
