using Tavrn.Node.Accounts;

namespace Tavrn.Node.Gateway;

/// <summary>A finished message about an event.</summary>
/// <param name="Message">The same bytes for everyone, so nobody may change them.</param>
/// <param name="Recipients">Who gets it, on all their devices that follow events.</param>
internal sealed record EventDelivery(byte[] Message, IReadOnlyList<AccountId> Recipients);
