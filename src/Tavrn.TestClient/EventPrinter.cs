using Tavrn.Client;
using Tavrn.Protocol.Messages;

namespace Tavrn.TestClient;

/// <summary>Shows in the console what happens on the Node.</summary>
internal sealed class EventPrinter : INodeListener
{
    public Task OnConnectedAsync(NodeHello hello)
    {
        string continuation = hello.IsResumed ? "Missed events follow." : "Starting from the current state.";
        Console.WriteLine($"Connected to \"{hello.NodeName}\" as {Describe(hello.Account)}. {continuation}");
        return Task.CompletedTask;
    }

    public Task OnEventAsync(Event change)
    {
        string text = change.ContentCase switch
        {
            Event.ContentOneofCase.AccountChanged => $"The account is now {Describe(change.AccountChanged)}.",
            Event.ContentOneofCase.SessionsChanged => "A device was logged in or out.",
            _ => "Something this version does not know.",
        };
        Console.WriteLine($"Event {change.EventId}: {text}");
        return Task.CompletedTask;
    }

    public Task OnDisconnectedAsync()
    {
        Console.WriteLine("The connection is lost. Connecting again.");
        return Task.CompletedTask;
    }

    private static string Describe(Account account)
    {
        return account.IsNodeAdmin ? $"{account.Username} (Node Admin)" : account.Username;
    }
}
