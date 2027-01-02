using Microsoft.AspNetCore.Http;
using Tavrn.Node.Accounts;

namespace Tavrn.Node.Exports;

/// <summary>Sends people everything that the Node stores about them.</summary>
internal sealed class AccountExport
{
    private readonly ExportArchive _archive;
    private readonly ExportSlots _slots;

    public AccountExport(ExportArchive archive, ExportSlots slots)
    {
        _archive = archive;
        _slots = slots;
    }

    /// <inheritdoc cref="ExportSlots.TryRunAsync"/>
    public Task<bool> TryRunAsync(AccountId account, Func<Task> run)
    {
        return _slots.TryRunAsync(account, run);
    }

    /// <summary>Sends the archive as the answer to a request.</summary>
    public Task SendAsync(HttpContext context, AccountId account)
    {
        return _archive.SendAsync(context, "tavrn-data.zip", Describe(account));
    }

    /// <summary>Says what belongs to an account, on all Servers together.</summary>
    public static ExportContent Describe(AccountId account)
    {
        return new ExportContent(
            AccountSections.All,
            AccountSections.FilesSql,
            account.Value,
            new ExportPosition(0, 0));
    }
}
