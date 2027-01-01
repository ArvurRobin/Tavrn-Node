using Tavrn.Node.Accounts;
using Tavrn.Node.Servers;

namespace Tavrn.Node.Chat;

/// <summary>Messages that are still to be deleted. Exactly one of channel, thread and author is set.</summary>
/// <param name="Id">Names the entry.</param>
/// <param name="Server">Where, or nothing for all Servers of an author.</param>
/// <param name="Channel">A channel that was deleted.</param>
/// <param name="Thread">A thread that was deleted.</param>
/// <param name="Author">Someone who wants the own messages to be deleted.</param>
/// <param name="LastMessage">Newer messages stay.</param>
internal sealed record RemovalRow(
    long Id,
    ServerNumber? Server,
    long? Channel,
    long? Thread,
    AccountId? Author,
    long LastMessage);
